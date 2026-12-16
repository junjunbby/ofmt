import fs from 'node:fs';
import path from 'node:path';

const outDirectory = 'artifacts/phase21/controls';
fs.mkdirSync(outDirectory, { recursive: true });

const pages = await (await fetch('http://127.0.0.1:9222/json')).json();
const page = pages.find(entry => entry.type === 'page' && entry.url.includes('onyxstudio.local'));
if (!page) {
    throw new Error('The Onyx Studio viewport page was not found.');
}

const socket = new WebSocket(page.webSocketDebuggerUrl);
await new Promise((resolve, reject) => {
    socket.addEventListener('open', resolve, { once: true });
    socket.addEventListener('error', reject, { once: true });
});

let nextId = 1;
const pending = new Map();
socket.addEventListener('message', event => {
    const message = JSON.parse(event.data);
    if (!message.id || !pending.has(message.id)) {
        return;
    }
    const { resolve, reject } = pending.get(message.id);
    pending.delete(message.id);
    if (message.error) {
        reject(new Error(message.error.message));
    } else {
        resolve(message.result);
    }
});

function send(method, params = {}) {
    const id = nextId++;
    socket.send(JSON.stringify({ id, method, params }));
    return new Promise((resolve, reject) => pending.set(id, { resolve, reject }));
}

async function evaluate(expression) {
    const result = await send('Runtime.evaluate', {
        expression,
        returnByValue: true,
        awaitPromise: true,
    });
    if (result.exceptionDetails) {
        throw new Error(result.exceptionDetails.text);
    }
    return result.result.value;
}

async function screenshot(name) {
    const result = await send('Page.captureScreenshot', { format: 'png' });
    fs.writeFileSync(path.join(outDirectory, name), Buffer.from(result.data, 'base64'));
}

async function mouse(type, x, y, extra = {}) {
    await send('Input.dispatchMouseEvent', {
        type,
        x,
        y,
        button: type === 'mouseWheel' ? 'none' : 'left',
        buttons: type === 'mouseMoved' ? 1 : type === 'mousePressed' ? 1 : 0,
        clickCount: type === 'mouseWheel' ? 0 : 1,
        ...extra,
    });
}

await send('Page.enable');
await send('Runtime.enable');

const metrics = await evaluate(`(() => {
    const canvas = document.querySelector('#canvas');
    const rect = canvas.getBoundingClientRect();
    return {
        width: window.innerWidth,
        height: window.innerHeight,
        canvas: { x: rect.x, y: rect.y, width: rect.width, height: rect.height },
        stats: window.onyxViewport?.getStats(),
    };
})()`);

const centerX = metrics.canvas.x + metrics.canvas.width * 0.55;
const centerY = metrics.canvas.y + metrics.canvas.height * 0.5;
await screenshot('cdp_before.png');

await mouse('mousePressed', centerX, centerY);
for (let step = 1; step <= 12; step++) {
    await mouse('mouseMoved', centerX + step * 10, centerY + step * 2, { button: 'left', buttons: 1 });
}
await mouse('mouseReleased', centerX + 120, centerY + 24);
await new Promise(resolve => setTimeout(resolve, 500));
await screenshot('cdp_rotated.png');

await send('Input.dispatchMouseEvent', {
    type: 'mouseWheel',
    x: centerX,
    y: centerY,
    deltaX: 0,
    deltaY: -240,
});
await new Promise(resolve => setTimeout(resolve, 500));
await screenshot('cdp_zoomed.png');

const after = await evaluate(`({
    stats: window.onyxViewport?.getStats(),
    assetName: document.querySelector('#asset-name')?.textContent,
    error: document.querySelector('#error:not(.hidden) #error-text')?.textContent || null,
})`);

const result = {
    metrics,
    after,
    page: page.url,
};
fs.writeFileSync(path.join(outDirectory, 'cdp_result.json'), JSON.stringify(result, null, 2));
console.log(JSON.stringify(result, null, 2));
socket.close();
