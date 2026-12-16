import fs from 'node:fs';

const out = process.argv[2] ?? 'artifacts/phase21/controls/live_stats.json';
const pages = await (await fetch('http://127.0.0.1:9222/json')).json();
const page = pages.find(entry => entry.type === 'page' && entry.url.includes('onyxstudio.local'));
if (!page) throw new Error('Onyx Studio viewport page not found.');

const socket = new WebSocket(page.webSocketDebuggerUrl);
await new Promise((resolve, reject) => {
    socket.addEventListener('open', resolve, { once: true });
    socket.addEventListener('error', reject, { once: true });
});

let nextId = 1;
const pending = new Map();
socket.addEventListener('message', event => {
    const message = JSON.parse(event.data);
    if (!message.id || !pending.has(message.id)) return;
    const { resolve, reject } = pending.get(message.id);
    pending.delete(message.id);
    if (message.error) reject(new Error(message.error.message));
    else resolve(message.result);
});

function send(method, params = {}) {
    const id = nextId++;
    socket.send(JSON.stringify({ id, method, params }));
    return new Promise((resolve, reject) => pending.set(id, { resolve, reject }));
}

const result = await send('Runtime.evaluate', {
    expression: `({
        stats: window.onyxViewport?.getStats(),
        assetName: document.querySelector('#asset-name')?.textContent,
        error: document.querySelector('#error:not(.hidden) #error-text')?.textContent || null
    })`,
    returnByValue: true,
});
const value = result.result.value;
fs.writeFileSync(out, JSON.stringify(value, null, 2));
console.log(JSON.stringify(value, null, 2));
socket.close();
