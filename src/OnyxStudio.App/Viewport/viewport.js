import * as THREE from 'three';
import { OrbitControls } from 'three/addons/controls/OrbitControls.js';
import { OBJLoader } from 'three/addons/loaders/OBJLoader.js';
import { MTLLoader } from 'three/addons/loaders/MTLLoader.js';
import { GLTFLoader } from 'three/addons/loaders/GLTFLoader.js';
import { FBXLoader } from 'three/addons/loaders/FBXLoader.js';

const state = {
    renderer: null,
    scene: null,
    camera: null,
    controls: null,
    grid: null,
    ground: null,
    shadowPlane: null,
    boxHelper: null,
    model: null,
    box: null,
    stats: null,
    current: null,
    wireframe: false,
    bounds: false,
    gridVisible: true,
    autoRotate: false,
    itemMode: false,
    itemPayload: null,
    highlightNumbers: true,
    lightingProfile: 'Studio',
    keyLight: null,
    rimLight: null,
    fillLight: null,
    environmentTexture: null,
    disposed: false,
};

const nameElement = document.getElementById('asset-name');
const statsElement = document.getElementById('asset-stats');
const eyebrowElement = document.getElementById('eyebrow');
const loadingElement = document.getElementById('loading');
const loadingText = document.getElementById('loading-text');
const errorElement = document.getElementById('error');
const errorText = document.getElementById('error-text');
const itemCardElement = document.getElementById('item-card');
const itemIconWrap = document.getElementById('item-icon-wrap');
const itemIconElement = document.getElementById('item-icon');
const itemKindElement = document.getElementById('item-kind');
const itemRarityElement = document.getElementById('item-rarity');
const itemAmmoElement = document.getElementById('item-ammo');
const itemNameElement = document.getElementById('item-name');
const itemIdElement = document.getElementById('item-id');
const itemSubtitleElement = document.getElementById('item-subtitle');
const itemDescriptionElement = document.getElementById('item-description');
const itemSupportElement = document.getElementById('item-support');
const itemStatsElement = document.getElementById('item-card-stats');
const itemTagsElement = document.getElementById('item-tags');
const itemHintElement = document.getElementById('item-hint');
const noModelElement = document.getElementById('no-model');
const noModelTitle = document.getElementById('no-model-title');
const noModelText = document.getElementById('no-model-text');

init();

function init() {
    try {
        const canvas = document.getElementById('canvas');
        state.renderer = new THREE.WebGLRenderer({
            canvas,
            antialias: true,
            alpha: false,
            preserveDrawingBuffer: true,
        });
        state.renderer.setPixelRatio(Math.min(window.devicePixelRatio || 1, 2));
        state.renderer.outputColorSpace = THREE.SRGBColorSpace;
        state.renderer.toneMapping = THREE.ACESFilmicToneMapping;
        state.renderer.toneMappingExposure = 1.08;
        state.renderer.shadowMap.enabled = true;
        state.renderer.shadowMap.type = THREE.PCFSoftShadowMap;

        state.scene = new THREE.Scene();
        state.scene.background = new THREE.Color(0x050506);
        state.scene.fog = new THREE.Fog(0x050506, 18, 44);

        state.camera = new THREE.PerspectiveCamera(42, 1, 0.01, 1000);
        state.camera.position.set(3.8, 2.8, 5.6);

        state.controls = new OrbitControls(state.camera, canvas);
        state.controls.enableDamping = true;
        state.controls.dampingFactor = 0.065;
        state.controls.screenSpacePanning = true;
        state.controls.target.set(0, 1, 0);
        state.controls.minDistance = 0.1;
        state.controls.maxDistance = 200;
        state.controls.autoRotateSpeed = 1.2;

        buildEnvironmentMap();

        state.scene.add(new THREE.HemisphereLight(0xffffff, 0x050506, 0.56));

        const key = new THREE.DirectionalLight(0xffffff, 2.5);
        key.position.set(5, 8, 6);
        key.castShadow = true;
        key.shadow.mapSize.set(1024, 1024);
        key.shadow.camera.near = 0.1;
        key.shadow.camera.far = 40;
        key.shadow.camera.left = -5;
        key.shadow.camera.right = 5;
        key.shadow.camera.top = 5;
        key.shadow.camera.bottom = -5;
        key.shadow.bias = -0.0006;
        key.shadow.normalBias = 0.02;
        state.keyLight = key;
        state.scene.add(key);

        const rim = new THREE.DirectionalLight(0xdadade, 0.85);
        rim.position.set(-6, 3, -4);
        state.rimLight = rim;
        state.scene.add(rim);

        const fill = new THREE.DirectionalLight(0xffe6d2, 0.4);
        fill.position.set(4, -2, -6);
        state.fillLight = fill;
        state.scene.add(fill);

        state.grid = new THREE.GridHelper(20, 20, 0x2c2c31, 0x17171a);
        state.grid.material.transparent = true;
        state.grid.material.opacity = 0.42;
        state.grid.material.depthWrite = false;
        state.scene.add(state.grid);

        state.ground = new THREE.Mesh(
            new THREE.CircleGeometry(6, 64),
            new THREE.ShadowMaterial({ opacity: 0.38, color: 0x000000 })
        );
        state.ground.rotation.x = -Math.PI / 2;
        state.ground.position.y = -0.002;
        state.ground.receiveShadow = true;
        state.scene.add(state.ground);

        new ResizeObserver(resize).observe(canvas);
        window.addEventListener('keydown', event => {
            if (event.key.toLowerCase() === 'r' && !event.ctrlKey && !event.metaKey && !event.altKey) {
                const tag = document.activeElement?.tagName;
                if (tag !== 'INPUT' && tag !== 'TEXTAREA') {
                    resetView();
                }
            }
        });
        resize();
        animate();
        post({ type: 'ready' });
    } catch (error) {
        fail(error);
    }
}

function buildEnvironmentMap() {
    try {
        const pmrem = new THREE.PMREMGenerator(state.renderer);
        const envScene = new THREE.Scene();
        envScene.background = new THREE.Color(0x0b0b0d);
        const geometry = new THREE.BoxGeometry(1, 1, 1);
        const materials = [];
        const panel = (color, intensity, position, scale) => {
            const material = new THREE.MeshBasicMaterial({ color });
            material.color.multiplyScalar(intensity);
            const mesh = new THREE.Mesh(geometry, material);
            mesh.position.set(position[0], position[1], position[2]);
            mesh.scale.set(scale[0], scale[1], scale[2]);
            envScene.add(mesh);
            materials.push(material);
        };

        // Neutral studio softboxes: white key, soft neutral rim, gentle warm fill, white strip.
        panel(0xffffff, 4.2, [0, 4, 1], [7, 0.1, 7]);
        panel(0xe8e8ec, 2.8, [-4, 1.5, 2], [0.1, 4, 6]);
        panel(0xfff0e2, 2.0, [4, 0.5, -3], [0.1, 3, 5]);
        panel(0xffffff, 1.5, [0, 1.5, -5], [5, 3, 0.1]);
        panel(0xffffff, 1.1, [0, -3, 2], [6, 0.1, 6]);

        const target = pmrem.fromScene(envScene, 0.05);
        state.environmentTexture = target.texture;
        state.scene.environment = target.texture;
        pmrem.dispose();
        geometry.dispose();
        for (const material of materials) {
            material.dispose();
        }
    } catch (error) {
        console.warn('Environment map could not be generated; using direct lights only.', error);
    }
}

function loadAsset(payload) {
    try {
        if (!payload || !payload.url) {
            throw new Error('No asset URL was supplied.');
        }

        enterMeshMode();
        disposeModel();
        state.current = payload;
        hideError();
        hideNoModel();
        setLoading(true, 'Loading model');
        nameElement.textContent = payload.name || 'Untitled asset';
        statsElement.textContent = 'Reading geometry...';

        const format = String(payload.format || '').toLowerCase();
        if (format === 'obj') {
            loadObj(payload);
            return;
        }

        if (format === 'fbx') {
            loadFbx(payload);
            return;
        }

        if (format === 'glb' || format === 'gltf') {
            loadGltf(payload);
            return;
        }

        throw new Error('The viewport supports OBJ, FBX, GLB and glTF.');
    } catch (error) {
        fail(error);
    }
}

function loadItem(payload) {
    try {
        if (!payload) {
            throw new Error('No item data was supplied.');
        }

        state.itemMode = true;
        document.body.classList.add('item-mode');
        state.itemPayload = payload;
        disposeModel();
        hideError();
        state.current = payload;
        eyebrowElement.textContent = 'ITEM VIEWPORT';
        renderItemCard(payload);
        itemCardElement.classList.remove('hidden');
        nameElement.textContent = payload.name || payload.displayName || 'Item';
        statsElement.textContent = payload.kindLabel
            ? `${payload.kindLabel} · ${payload.rarityText || 'Unknown rarity'} · ${payload.supported ? 'Supported' : 'Read-only'}`
            : '';

        if (!payload.hasModel || !payload.url) {
            setLoading(false);
            showNoModel(payload.hint || 'No 3D model resolved for this item.', payload.name || 'Item');
            post({ type: 'item-shown', hasModel: false });
            return;
        }

        hideNoModel();
        setLoading(true, 'Loading item model');
        const format = String(payload.format || '').toLowerCase();
        if (format === 'obj') {
            loadObj(payload);
            return;
        }

        if (format === 'fbx') {
            loadFbx(payload);
            return;
        }

        if (format === 'glb' || format === 'gltf') {
            loadGltf(payload);
            return;
        }

        setLoading(false);
        showNoModel(`The model format '${format || 'unknown'}' is not supported by the viewport (use OBJ, FBX, GLB or glTF).`, payload.name || 'Item');
        post({ type: 'item-shown', hasModel: false });
    } catch (error) {
        fail(error);
    }
}

function enterMeshMode() {
    state.itemMode = false;
    state.itemPayload = null;
    document.body.classList.remove('item-mode');
    itemCardElement.classList.add('hidden');
    hideNoModel();
    eyebrowElement.textContent = 'MESH VIEWPORT';
}

const numberPattern = /(?<![\p{L}\p{N}_.])[+-]?(?:(?:\d{1,3}(?:,\d{3})+)|\d+)(?:[.,]\d+)?(?:[eE][+-]?\d+)?%?(?![\p{L}\p{N}_])/gu;

function appendNumberText(element, text) {
    const value = text == null ? '' : String(text);
    element.replaceChildren();
    if (!state.highlightNumbers) {
        element.append(document.createTextNode(value));
        return;
    }
    let lastIndex = 0;
    for (const match of value.matchAll(numberPattern)) {
        if (match.index > lastIndex) {
            element.append(document.createTextNode(value.slice(lastIndex, match.index)));
        }
        const span = document.createElement('span');
        span.className = 'num';
        span.textContent = match[0];
        element.append(span);
        lastIndex = match.index + match[0].length;
    }
    if (lastIndex < value.length) {
        element.append(document.createTextNode(value.slice(lastIndex)));
    }
}

function renderItemCard(payload) {
    const rarityColor = payload.rarityColor || '#a6a6ac';
    itemCardElement.style.setProperty('--rarity-accent', rarityColor);
    itemKindElement.textContent = payload.kindLabel || 'Item';
    itemRarityElement.textContent = payload.rarityText || 'Unknown rarity';
    itemRarityElement.style.color = rarityColor;
    itemAmmoElement.textContent = payload.ammoType || '';
    itemAmmoElement.classList.toggle('hidden', !payload.ammoType);
    itemNameElement.textContent = payload.name || payload.id || 'Item';
    itemIdElement.textContent = [payload.id, payload.className].filter(Boolean).join('  ·  ');
    appendNumberText(itemSubtitleElement, payload.subtitle || '');
    appendNumberText(itemDescriptionElement, payload.description || '');
    itemDescriptionElement.classList.toggle('hidden', !payload.description);

    if (payload.hasIcon && payload.iconUrl) {
        itemIconElement.src = payload.iconUrl;
        itemIconWrap.classList.remove('hidden');
    } else {
        itemIconElement.removeAttribute('src');
        itemIconWrap.classList.add('hidden');
    }

    if (!payload.supported && payload.supportNote) {
        itemSupportElement.textContent = payload.supportNote;
        itemSupportElement.classList.remove('hidden');
    } else {
        itemSupportElement.textContent = '';
        itemSupportElement.classList.add('hidden');
    }

    itemStatsElement.replaceChildren();
    const stats = Array.isArray(payload.cardStats) ? payload.cardStats : [];
    for (const stat of stats) {
        const row = document.createElement('div');
        row.className = 'item-stat';
        const label = document.createElement('span');
        label.className = 'item-stat-label';
        label.textContent = stat.label || '';
        const value = document.createElement('span');
        value.className = 'item-stat-value';
        const valueText = stat.value || '—';
        appendNumberText(value, valueText);
        if (String(valueText).length > 16) {
            value.classList.add('long');
        }
        row.append(label, value);
        itemStatsElement.append(row);
    }

    itemTagsElement.replaceChildren();
    const tags = Array.isArray(payload.tags) ? payload.tags.filter(Boolean).slice(0, 8) : [];
    for (const tag of tags) {
        const chip = document.createElement('span');
        chip.className = 'item-tag';
        chip.textContent = tag;
        itemTagsElement.append(chip);
    }

    itemHintElement.textContent = payload.hint || '';
}

function showNoModel(hint, title) {
    noModelTitle.textContent = `No 3D model for ${title || 'this item'}`;
    noModelText.textContent = hint || '';
    noModelElement.classList.remove('hidden');
}

function hideNoModel() {
    noModelElement.classList.add('hidden');
    noModelText.textContent = '';
}

function loadObj(payload) {
    const loader = new OBJLoader();
    const loadWithoutMaterials = () => {
        loader.load(
            payload.url,
            object => onLoaded(object, ['Material library unavailable; showing geometry only.']),
            onProgress,
            error => handleLoadError(error, payload.url)
        );
    };

    if (!payload.mtlUrl) {
        loadWithoutMaterials();
        return;
    }

    const mtlLoader = new MTLLoader();
    mtlLoader.setResourcePath(new URL('.', payload.mtlUrl).href);
    mtlLoader.load(payload.mtlUrl, materials => {
        try {
            materials.preload();
            loader.setMaterials(materials);
            loader.load(payload.url, object => onLoaded(object), onProgress, error => handleLoadError(error, payload.url));
        } catch (error) {
            handleLoadError(error, payload.url);
        }
    }, undefined, () => loadWithoutMaterials());
}

function loadFbx(payload) {
    const loader = new FBXLoader();
    loader.load(
        payload.url,
        object => onLoaded(object, []),
        onProgress,
        error => handleLoadError(error, payload.url)
    );
}

function loadGltf(payload) {
    const loader = new GLTFLoader();
    loader.load(
        payload.url,
        gltf => onLoaded(gltf.scene),
        onProgress,
        error => handleLoadError(error, payload.url)
    );
}

function handleLoadError(error, url) {
    const message = error?.message || String(error || `Could not load ${url}`);
    if (state.itemMode) {
        setLoading(false);
        showNoModel(`The model could not be loaded: ${message}`, state.itemPayload?.name || 'this item');
    }

    fail(new Error(`Could not load ${url}: ${message}`));
}

function enhanceMaterials(object) {
    const materialNames = new Set();
    const textureKeys = new Set();
    let vertexCount = 0;
    let triangleCount = 0;

    object.traverse(child => {
        if (!child.isMesh) {
            return;
        }

        child.castShadow = true;
        child.receiveShadow = true;
        const geometry = child.geometry;
        if (geometry) {
            if (geometry.index) {
                triangleCount += Math.floor(geometry.index.count / 3);
            } else if (geometry.attributes.position) {
                triangleCount += Math.floor(geometry.attributes.position.count / 3);
            }

            vertexCount += geometry.attributes.position?.count || 0;
            if (!geometry.attributes.normal) {
                geometry.computeVertexNormals();
            }
        }

        const materials = Array.isArray(child.material) ? child.material : [child.material];
        const upgraded = materials.map(material => upgradeMaterial(material, materialNames, textureKeys));
        child.material = Array.isArray(child.material) ? upgraded : upgraded[0];
    });

    return { vertexCount, triangleCount, materialNames, textureKeys };
}

function upgradeMaterial(material, materialNames, textureKeys) {
    if (!material) {
        return material;
    }

    materialNames.add(material.name || 'Material');
    let standard = material;
    if (!material.isMeshStandardMaterial) {
        standard = new THREE.MeshStandardMaterial({
            name: material.name || 'Material',
            color: material.color ? material.color.clone() : new THREE.Color(0xd0d0d4),
            map: material.map || null,
            emissive: material.emissive ? material.emissive.clone() : new THREE.Color(0x000000),
            emissiveMap: material.emissiveMap || null,
            transparent: Boolean(material.transparent) || Boolean(material.map && material.alphaTest > 0),
            opacity: typeof material.opacity === 'number' ? material.opacity : 1,
            alphaTest: material.map ? 0.05 : 0,
            side: THREE.DoubleSide,
            roughness: 0.58,
            metalness: 0.12,
            envMapIntensity: 1.05,
        });
    }

    standard.side = THREE.DoubleSide;
    standard.wireframe = state.wireframe;
    standard.envMapIntensity = standard.envMapIntensity || 1.05;
    if (typeof standard.roughness !== 'number') {
        standard.roughness = 0.6;
    }

    if (typeof standard.metalness !== 'number') {
        standard.metalness = 0.1;
    }

    for (const map of [
        standard.map,
        standard.normalMap,
        standard.roughnessMap,
        standard.metalnessMap,
        standard.emissiveMap,
        standard.aoMap,
        standard.alphaMap,
    ]) {
        if (!map) {
            continue;
        }

        map.colorSpace = map === standard.map || map === standard.emissiveMap
            ? THREE.SRGBColorSpace
            : THREE.NoColorSpace;
        textureKeys.add(map.uuid || map.name || map.id || 'texture');
    }

    if (standard.map) {
        standard.transparent = true;
        standard.alphaTest = Math.max(0.01, standard.alphaTest || 0.05);
    }

    standard.needsUpdate = true;
    return standard;
}

function onLoaded(object, warnings = []) {
    try {
        if (!object) {
            throw new Error('The loader returned no object.');
        }

        object.name = state.current?.name || 'Onyx asset';
        const displayScale = Number(state.current?.scale);
        if (Number.isFinite(displayScale) && displayScale > 0 && Math.abs(displayScale - 1) > 0.000001) {
            object.scale.multiplyScalar(displayScale);
        }

        object.updateMatrixWorld(true);
        const { vertexCount, triangleCount, materialNames, textureKeys } = enhanceMaterials(object);
        if (triangleCount === 0) {
            throw new Error('The loaded object contains no triangles.');
        }

        const box = new THREE.Box3().setFromObject(object);
        if (box.isEmpty()) {
            throw new Error('The loaded object has no bounds.');
        }

        state.model = object;
        state.box = box.clone();
        state.scene.add(object);
        state.boxHelper = new THREE.Box3Helper(box, 0xf5f5f7);
        state.boxHelper.material.depthTest = false;
        state.boxHelper.material.transparent = true;
        state.boxHelper.material.opacity = 0.8;
        state.boxHelper.visible = state.bounds;
        state.scene.add(state.boxHelper);

        const size = box.getSize(new THREE.Vector3());
        const floorY = box.min.y - Math.max(0.001, size.y * 0.002);
        state.grid.position.y = floorY;
        state.grid.scale.setScalar(Math.max(1, Math.max(size.x, size.z) / 10));
        state.ground.position.y = floorY - Math.max(0.0005, size.y * 0.001);

        const extent = Math.max(size.x, size.y, size.z, 1);
        if (state.keyLight) {
            const shadowExtent = Math.max(2, extent * 2.4);
            state.keyLight.shadow.camera.left = -shadowExtent;
            state.keyLight.shadow.camera.right = shadowExtent;
            state.keyLight.shadow.camera.top = shadowExtent;
            state.keyLight.shadow.camera.bottom = -shadowExtent;
            state.keyLight.shadow.camera.far = Math.max(20, extent * 12);
            state.keyLight.shadow.camera.updateProjectionMatrix();
            state.keyLight.position.set(extent * 1.6, extent * 2.4, extent * 1.9);
        }

        fitCamera(box);

        state.stats = {
            vertices: vertexCount,
            triangles: triangleCount,
            materials: materialNames.size,
            textures: textureKeys.size,
            bounds: {
                min: { x: box.min.x, y: box.min.y, z: box.min.z },
                max: { x: box.max.x, y: box.max.y, z: box.max.z },
                size: { x: size.x, y: size.y, z: size.z },
            },
            warnings,
        };

        nameElement.textContent = state.current?.name || 'Onyx asset';
        const materialLabel = materialNames.size === 1 ? 'material' : 'materials';
        statsElement.textContent = `${formatNumber(vertexCount)} vertices · ${formatNumber(triangleCount)} triangles · ${materialNames.size} ${materialLabel}`;
        if (state.itemMode && state.itemPayload) {
            hideNoModel();
            itemHintElement.textContent = state.itemPayload.hint || '';
            statsElement.textContent = `${state.itemPayload.kindLabel || 'Item'}  ·  ${formatNumber(vertexCount)} vertices  ·  ${formatNumber(triangleCount)} triangles`;
        }

        setLoading(false);
        post({ type: 'loaded', ...state.stats });
    } catch (error) {
        if (state.itemMode) {
            setLoading(false);
            showNoModel(error?.message || 'The loaded object could not be displayed.', state.itemPayload?.name || 'this item');
        }

        fail(error);
    }
}

function fitCamera(box) {
    const size = box.getSize(new THREE.Vector3());
    const center = box.getCenter(new THREE.Vector3());
    const radius = Math.max(size.length() * 0.5, 0.1);
    const fov = THREE.MathUtils.degToRad(state.camera.fov);
    const distance = radius / Math.sin(fov / 2) * 1.18;
    const direction = new THREE.Vector3(1, 0.62, 1.18).normalize();

    state.camera.position.copy(center).add(direction.multiplyScalar(distance));
    state.camera.near = Math.max(0.001, distance / 2000);
    state.camera.far = distance * 120;
    state.camera.updateProjectionMatrix();
    state.controls.target.copy(center);
    state.controls.minDistance = Math.max(0.01, radius * 0.08);
    state.controls.maxDistance = radius * 24;
    state.controls.update();
}

function disposeModel() {
    if (state.model) {
        state.scene.remove(state.model);
        state.model.traverse(child => {
            if (!child.isMesh) {
                return;
            }

            child.geometry?.dispose();
            const materials = Array.isArray(child.material) ? child.material : [child.material];
            for (const material of materials) {
                if (!material) {
                    continue;
                }

                for (const value of Object.values(material)) {
                    if (value && value.isTexture) {
                        value.dispose();
                    }
                }

                material.dispose();
            }
        });
        state.model = null;
    }

    if (state.boxHelper) {
        state.scene.remove(state.boxHelper);
        state.boxHelper.geometry?.dispose();
        state.boxHelper.material?.dispose();
        state.boxHelper = null;
    }

    state.box = null;
    state.stats = null;
}

function setWireframe(value) {
    state.wireframe = Boolean(value);
    state.model?.traverse(child => {
        if (!child.isMesh) {
            return;
        }

        const materials = Array.isArray(child.material) ? child.material : [child.material];
        for (const material of materials) {
            if (material) {
                material.wireframe = state.wireframe;
                material.needsUpdate = true;
            }
        }
    });
}

function setBoundingBox(value) {
    state.bounds = Boolean(value);
    if (state.boxHelper) {
        state.boxHelper.visible = state.bounds;
    }
}

function setGrid(value) {
    state.gridVisible = Boolean(value);
    if (state.grid) {
        state.grid.visible = state.gridVisible;
    }

    if (state.ground) {
        state.ground.visible = state.gridVisible;
    }
}

function setAutoRotate(value) {
    state.autoRotate = Boolean(value);
    state.controls.autoRotate = state.autoRotate;
}

function setNumberOptions(options) {
    const settings = options || {};
    state.highlightNumbers = settings.highlight !== false;
    if (typeof settings.color === 'string' && settings.color) {
        document.documentElement.style.setProperty('--number-accent', settings.color);
    }
    if (state.itemPayload) {
        renderItemCard(state.itemPayload);
    }
}

function setLightingProfile(value) {
    const profiles = {
        Studio: { key: 2.5, rim: 0.85, fill: 0.4, environment: 1.0 },
        Soft: { key: 1.65, rim: 0.5, fill: 0.35, environment: 0.72 },
        Contrast: { key: 3.4, rim: 1.35, fill: 0.12, environment: 1.3 },
    };
    const profile = profiles[value] || profiles.Studio;
    state.lightingProfile = profiles[value] ? value : 'Studio';
    if (state.keyLight) state.keyLight.intensity = profile.key;
    if (state.rimLight) state.rimLight.intensity = profile.rim;
    if (state.fillLight) state.fillLight.intensity = profile.fill;
    if (state.scene) state.scene.environmentIntensity = profile.environment;
}

function setBackground(value) {
    const colors = {
        studio: 0x050506,
        graphite: 0x111113,
        blue: 0x050506,
    };
    const color = colors[value] ?? colors.studio;
    state.scene.background = new THREE.Color(color);
    state.scene.fog.color = new THREE.Color(color);
}

function resetView() {
    if (state.box) {
        fitCamera(state.box);
    }
}

function captureThumbnail(size = 512) {
    if (!state.model || !state.box) {
        return null;
    }

    const previousBackground = state.scene.background;
    const previousFog = state.scene.fog?.color.clone();
    const previousGrid = state.grid.visible;
    const previousBounds = state.boxHelper?.visible ?? false;
    const previousWireframe = state.wireframe;
    const previousPosition = state.camera.position.clone();
    const previousTarget = state.controls.target.clone();
    const previousAspect = state.camera.aspect;
    const previousSize = state.renderer.getSize(new THREE.Vector2());
    const previousPixelRatio = state.renderer.getPixelRatio();

    try {
        state.scene.background = new THREE.Color(0x111113);
        if (state.scene.fog) {
            state.scene.fog.color.set(0x111113);
        }

        setWireframe(false);
        state.grid.visible = false;
        if (state.ground) {
            state.ground.visible = false;
        }

        if (state.boxHelper) {
            state.boxHelper.visible = false;
        }

        state.renderer.setPixelRatio(1);
        state.renderer.setSize(size, size, false);
        state.camera.aspect = 1;
        state.camera.updateProjectionMatrix();
        fitCamera(state.box);
        state.renderer.render(state.scene, state.camera);
        return state.renderer.domElement.toDataURL('image/png');
    } finally {
        state.scene.background = previousBackground;
        if (state.scene.fog && previousFog) {
            state.scene.fog.color.copy(previousFog);
        }

        state.grid.visible = previousGrid;
        if (state.ground) {
            state.ground.visible = previousGrid;
        }

        state.boxHelper && (state.boxHelper.visible = previousBounds);
        setWireframe(previousWireframe);
        state.camera.position.copy(previousPosition);
        state.controls.target.copy(previousTarget);
        state.camera.aspect = previousAspect;
        state.camera.updateProjectionMatrix();
        state.controls.update();
        state.renderer.setPixelRatio(previousPixelRatio);
        state.renderer.setSize(previousSize.x, previousSize.y, false);
        resize();
        state.renderer.render(state.scene, state.camera);
    }
}

function getStats() {
    return state.stats;
}

function onProgress(event) {
    if (!event || !event.total) {
        return;
    }

    const percent = Math.round(event.loaded / event.total * 100);
    setLoading(true, `Loading model ${percent}%`);
}

function resize() {
    const canvas = state.renderer?.domElement;
    if (!canvas) {
        return;
    }

    const width = canvas.clientWidth || 1;
    const height = canvas.clientHeight || 1;
    state.renderer.setSize(width, height, false);
    state.camera.aspect = width / height;
    state.camera.updateProjectionMatrix();
}

function animate() {
    if (state.disposed) {
        return;
    }

    requestAnimationFrame(animate);
    state.controls.update();
    state.renderer.render(state.scene, state.camera);
}

function setLoading(value, text) {
    loadingElement.classList.toggle('hidden', !value);
    if (text) {
        loadingText.textContent = text;
    }
}

function hideError() {
    errorElement.classList.add('hidden');
    errorText.textContent = '';
}

function fail(error) {
    const message = error?.message || String(error);
    setLoading(false);
    errorText.textContent = message;
    errorElement.classList.remove('hidden');
    if (!state.itemMode) {
        statsElement.textContent = 'The viewport could not display this file.';
    }

    post({ type: 'error', message, details: error?.stack || '' });
    console.error(error);
}

function post(message) {
    try {
        window.chrome?.webview?.postMessage(message);
    } catch (error) {
        console.error('postMessage failed', error);
    }
}

function formatNumber(value) {
    return new Intl.NumberFormat('en-US').format(value);
}

window.onyxViewport = {
    loadAsset,
    loadItem,
    setWireframe,
    setBoundingBox,
    setGrid,
    setAutoRotate,
    setNumberOptions,
    setLightingProfile,
    setBackground,
    resetView,
    captureThumbnail,
    getStats,
};

window.addEventListener('error', event => {
    if (event.error) {
        fail(event.error);
    }
});
