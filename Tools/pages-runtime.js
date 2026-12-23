// The origin is public. This is a redistribution deterrent, not a private key store.
function viewerAllowed(home) {
    if (location.origin !== home.origin || ![home.pathname, home.pathname + "index.html"].includes(location.pathname))
        return false;
    try {
        return window.top.location.origin === home.origin;
    } catch {
        return false;
    }
}

function configureViewer(config, container) {
    const mobile = /iPhone|iPad|iPod|Android/i.test(navigator.userAgent) ||
        (navigator.platform === "MacIntel" && navigator.maxTouchPoints > 1);
    if (mobile) {
        const meta = document.createElement("meta");
        meta.name = "viewport";
        meta.content = "width=device-width, initial-scale=1, user-scalable=no";
        document.head.appendChild(meta);
        container.className = "unity-mobile";
        document.querySelector("#viewer-camera-guide").textContent = "单指横滑空白处转动角色，双指同向滑动环绕，捏合缩放。双击空白处复位。";
        bindTouch(container.querySelector("canvas"));
        // Budget the backing buffer, leaving CSS layout and touch coordinates to Unity.
        const low = navigator.deviceMemory <= 4 || navigator.hardwareConcurrency <= 4;
        const area = Math.max(1, screen.width * screen.height);
        config.devicePixelRatio = Math.min(devicePixelRatio, low ? 1.25 : 1.7,
            Math.sqrt((low ? 600000 : 1000000) / area));
    }
    // The packed scene already contains the phone's full displayed resolution.
    config.viewerMipLimit = mobile ? 0 : 1024;
}

function viewerCacheName() {
    return "silk-viewer-mobile-v1:" + location.pathname.replace(/index[.]html$/, "");
}

async function openViewerCache() {
    try { return window.caches ? await caches.open(viewerCacheName()) : null; }
    catch { return null; }
}

async function cleanViewerCache(cache, keep) {
    if (!cache) return;
    try {
        const urls = new Set(keep.map(url => new URL(url, location.href).href));
        for (const entry of await cache.keys())
            if (!urls.has(entry.url)) await cache.delete(entry);
    } catch { /* Storage may be disabled or full. */ }
}

// Cache immutable release files. If a stored response fails to decode, retry
// once from the network; storage errors must never prevent the viewer opening.
async function readViewerAsset(cachePromise, url, decode, signal) {
    const cache = await cachePromise;
    let hit;
    if (cache) {
        try { hit = await cache.match(url); } catch { /* Read from the network. */ }
        if (hit) {
            try { return await decode(hit); }
            catch {
                try { await cache.delete(url); } catch { /* Best effort. */ }
            }
        }
    }
    const response = await fetch(url, {cache: hit ? "reload" : "force-cache", signal});
    if (!response.ok) throw new Error("HTTP " + response.status + " " + url);
    let writing;
    if (cache) {
        try { writing = cache.put(url, response.clone()).catch(() => {}); }
        catch { /* Continue if cloning or storing the response is unsupported. */ }
    }
    try { return await decode(response); }
    catch (error) {
        if (cache) {
            await writing;
            try { await cache.delete(url); } catch { /* Best effort. */ }
        }
        throw error;
    }
}

async function* viewerParts(response, lengths, onProgress) {
    // Use the release's frame lengths, not the HTTP transfer size.
    const total = lengths.reduce((sum, size) => sum + size, 0);
    const body = response.body || new Blob([await response.arrayBuffer()]).stream();
    const reader = body.getReader();
    let index = 0, received = 0, filled = 0;
    let bytes = new Uint8Array(lengths[0]);
    try {
        for (;;) {
            const {value, done} = await reader.read();
            if (done) break;
            received += value.length;
            if (received > total) throw new Error("Invalid asset length");
            onProgress(received / total);
            for (let start = 0; start < value.length;) {
                const n = Math.min(bytes.length - filled, value.length - start);
                bytes.set(value.subarray(start, start + n), filled);
                filled += n;
                start += n;
                if (filled === bytes.length) {
                    yield bytes;
                    filled = 0;
                    if (++index < lengths.length) bytes = new Uint8Array(lengths[index]);
                }
            }
        }
        if (index !== lengths.length) throw new Error("Incomplete asset download");
    } finally { reader.releaseLock(); }
}

async function unpackViewer(response, wasmName, spec, onProgress, data) {
    if (!window.crypto?.subtle || typeof DecompressionStream === "undefined")
        throw new Error("请使用支持安全解码的新版浏览器。");

    const base = new URL("./", location.href).href + "|" + wasmName + "|";
    const encoder = new TextEncoder();
    let index = spec.first, offset = 0;
    for await (const bytes of viewerParts(response, spec.lengths, onProgress)) {
        const context = encoder.encode(base + spec.tag + "|" + index++);
        const digest = await crypto.subtle.digest("SHA-256", context);
        const key = await crypto.subtle.importKey("raw", digest, "AES-GCM", false, ["decrypt"]);
        const compressed = await crypto.subtle.decrypt({
            name: "AES-GCM", iv: bytes.subarray(0, 12), additionalData: context
        }, key, bytes.subarray(12));
        const stream = new Blob([compressed]).stream().pipeThrough(new DecompressionStream("gzip"));
        const buffer = await new Response(stream).arrayBuffer();
        const part = restoreViewerData(new Uint8Array(buffer));
        data.set(part, offset);
        offset += part.length;
    }
    if (offset !== data.length) throw new Error("Invalid asset group size");
}

async function loadViewerGroups(cache, wasmName, spec, progress, magic, signal, pending) {
    const data = new Uint8Array(spec.size);
    const sizes = spec.groups.map(group => group.lengths.reduce((sum, n) => sum + n, 0));
    const total = sizes.reduce((sum, n) => sum + n, 0);
    const loaded = sizes.map(() => 0);
    await Promise.all(spec.groups.map(async (group, i) => {
        if (pending?.url === group.url) await pending.done;
        if (signal?.aborted) throw signal.reason;
        const target = data.subarray(group.offset, spec.groups[i + 1]?.offset ?? data.length);
        const update = p => {
            loaded[i] = sizes[i] * p;
            progress(loaded.reduce((sum, n) => sum + n, 0) / total);
        };
        return readViewerAsset(cache, group.url, r =>
            unpackViewer(r, wasmName, {...group, tag: spec.tag}, update, target), signal);
    }));
    if (magic && new TextDecoder().decode(data.subarray(0, magic.length)) !== magic)
        throw new Error("资源格式错误，请刷新重试。");
    return data;
}

// Unity's camera reads Mouse.current. Translate only canvas touches, so HTML
// controls retain native taps and a touch never fires both UI input paths.
function bindTouch(canvas) {
    canvas.style.touchAction = "none";
    let finger = null, pair = null, pointerType = null;
    // The Unity camera consumes Mouse.current. Keep the physical device type
    // for UI controls when this adapter turns a finger into mouse input.
    function rememberSource(event) {
        pointerType = event.pointerType;
        canvas.viewerTouchMouse = pointerType === "touch";
    }
    canvas.addEventListener("pointerdown", rememberSource, true);
    canvas.addEventListener("pointermove", rememberSource, true);
    function mouse(type, point, buttons, button = 0) {
        canvas.dispatchEvent(new MouseEvent(type, {
            bubbles: true, cancelable: true, view: window, buttons, button,
            clientX: point.clientX, clientY: point.clientY
        }));
    }
    function release() {
        if (finger) mouse("mouseup", finger, 0);
        if (pair?.mode === "orbit") mouse("mouseup", pair.point, 0, 2);
        finger = pair = pointerType = null;
    }
    function twoFingers(a, b) {
        const point = {clientX: (a.clientX + b.clientX) / 2, clientY: (a.clientY + b.clientY) / 2};
        const distance = Math.hypot(a.clientX - b.clientX, a.clientY - b.clientY);
        if (!pair) {
            release();
            canvas.dispatchEvent(new Event("viewer-multitouch"));
            pair = {point, distance, mode: null};
            return;
        }
        const spread = distance - pair.distance;
        if (!pair.mode) {
            const travel = Math.hypot(point.clientX - pair.point.clientX, point.clientY - pair.point.clientY);
            if (Math.max(travel, Math.abs(spread)) < 8) return;
            // Lock the gesture until release so imperfect pinches never orbit.
            pair.mode = Math.abs(spread) >= travel ? "zoom" : "orbit";
            if (pair.mode === "orbit") {
                mouse("mousemove", pair.point, 0);
                mouse("mousedown", pair.point, 2, 2);
            }
        }
        pair.point = point;
        if (pair.mode === "orbit") {
            mouse("mousemove", point, 2, 2);
        } else if (Math.abs(spread) >= 36) {
            mouse("mousemove", point, 0);
            canvas.dispatchEvent(new WheelEvent("wheel", {
                bubbles: true, cancelable: true, view: window, ...point,
                deltaY: spread > 0 ? -100 : 100
            }));
            pair.distance = distance;
        }
    }
    function handle(event) {
        if (event.cancelable) event.preventDefault();
        event.stopImmediatePropagation();
        const points = event.targetTouches;
        if (event.type === "touchcancel" || !points.length) {
            if (event.type === "touchend" && finger && event.changedTouches.length)
                finger = event.changedTouches[0];
            release();
        } else if (points.length >= 2) {
            twoFingers(points[0], points[1]);
        } else if (pair) {
            // Lifting one finger ends the gesture without starting a new grab.
            release();
        } else if (event.type === "touchstart") {
            canvas.viewerTouchMouse = pointerType !== "pen" && points[0].touchType !== "stylus";
            finger = points[0];
            mouse("mousemove", finger, 0);
            mouse("mousedown", finger, 1);
        } else if (finger && event.type === "touchmove") {
            finger = points[0];
            mouse("mousemove", finger, 1);
        }
    }
    for (const type of ["touchstart", "touchmove", "touchend", "touchcancel"])
        canvas.addEventListener(type, handle, { capture: true, passive: false });
    window.addEventListener("blur", release);
}

async function compileViewer(response) {
    const body = response.body || new Blob([await response.arrayBuffer()]).stream();
    const module = new Response(body.pipeThrough(new DecompressionStream("gzip")), {
        headers: {"Content-Type": "application/wasm"}
    });
    if (typeof WebAssembly.compileStreaming === "function")
        return WebAssembly.compileStreaming(module);
    return WebAssembly.compile(await module.arrayBuffer());
}

function loadViewerScript(url) {
    return new Promise((resolve, reject) => {
        const script = document.createElement("script");
        script.onload = () => { script.remove(); resolve(); };
        script.onerror = () => {
            script.remove();
            reject(new Error("无法加载运行脚本，请刷新重试。"));
        };
        script.src = url;
        document.body.appendChild(script);
    });
}

async function loadViewerFramework(response) {
    const blob = new Blob([await response.arrayBuffer()], {type: "application/javascript"});
    const url = URL.createObjectURL(blob);
    try {
        await loadViewerScript(url);
        if (typeof window.unityFramework !== "function") throw new Error("运行脚本无效，请刷新重试。");
        const framework = window.unityFramework;
        window.unityFramework = null;
        return framework;
    } finally { URL.revokeObjectURL(url); }
}

// Warm only encrypted bytes, one group at a time. Unity retains each prefab
// after the first selection, so no second copy of a decoded actor stays in JS.
function viewerActorQueue(cache, actors) {
    let queue = Object.values(actors).flatMap(actor => actor.groups);
    let active, selecting = false;
    async function store(url, request) {
        const storage = await cache;
        if (!storage) { queue = []; return; }
        if (await storage.match(url) || request.paused) return;
        // Use an explicit abort event for speculative transfers. Browser fetch
        // observers can clone the stream and leak an unhandled abort to Unity.
        const xhr = new XMLHttpRequest();
        request.xhr = xhr;
        const blob = await new Promise((resolve, reject) => {
            xhr.open("GET", url);
            xhr.responseType = "blob";
            xhr.timeout = 20000;
            xhr.onload = () => xhr.status === 200 ? resolve(xhr.response)
                : reject(new Error("HTTP " + xhr.status));
            xhr.onabort = () => resolve(null);
            xhr.onerror = xhr.ontimeout = e => reject(new Error("Prefetch " + e.type));
            xhr.send();
        });
        if (blob) await storage.put(url, new Response(blob));
    }
    function warm() {
        if (active || selecting || !queue.length || document.hidden) return;
        const net = navigator.connection;
        if (net?.saveData || net?.type === "cellular" || /2g|3g/.test(net?.effectiveType)) return;
        const group = queue.shift();
        active = {url: group.url, group};
        active.done = store(group.url, active).catch(error => {
            console.warn("Character prefetch stopped", group.url, error);
            queue = [];
        }).finally(() => {
            active = null;
            warm();
        });
    }
    function pause() {
        if (!active || active.paused) return;
        active.paused = true;
        queue.unshift(active.group);
        active.xhr?.abort();
    }
    document.addEventListener("visibilitychange", () => {
        if (!document.hidden) warm();
        else if (!selecting) pause();
    });
    return {
        warm,
        select(actor) {
            selecting = true;
            queue = queue.filter(group => !actor.groups.includes(group));
            if (active && !actor.groups.includes(active.group)) pause();
            return active;
        },
        resume() {
            selecting = false;
            warm();
        }
    };
}

async function startViewer(canvas, config, loaderUrl, scene, actors, details) {
    const cache = openViewerCache();
    const codeUrl = config.codeUrl + ".gz.bin";
    const keep = [config.frameworkUrl, codeUrl];
    for (const spec of [scene, ...Object.values(actors), ...Object.values(details)])
        for (const group of spec.groups) keep.push(group.url);
    config.loadViewerMip = async key => {
        const spec = details[key];
        if (!spec) throw new Error("Unknown texture level: " + key);
        return loadViewerGroups(cache, config.codeUrl, spec, () => {}, null);
    };
    const progress = p => brandLoading.progress(.60 * p);
    let [data, module, framework] = await Promise.all([
        loadViewerGroups(cache, config.codeUrl, scene, progress, "UnityWebData1.0"),
        readViewerAsset(cache, codeUrl, compileViewer),
        readViewerAsset(cache, config.frameworkUrl, loadViewerFramework),
        loadViewerScript(loaderUrl)
    ]);
    brandLoading.progress(.70);
    const queue = viewerActorQueue(cache, actors);
    queue.warm();
    let actorError;
    config.loadViewerActor = async id => {
        actorError?.remove();
        const actor = actors[id];
        if (!actor?.groups) throw new Error("Unknown character: " + id);
        // Release the roster on a stalled connection, even on slow links that
        // need several minutes to transfer a whole character.
        const controller = new AbortController();
        let timer;
        function progress() {
            clearTimeout(timer);
            timer = setTimeout(() => controller.abort(), 30000);
        }
        progress();
        try {
            const data = await loadViewerGroups(cache, config.codeUrl, actor, progress,
                "UnityFS\0", controller.signal, queue.select(actor));
            return data.buffer;
        } catch (error) {
            controller.abort();
            // Unity's default banner covers the very portraits needed for retry.
            const message = document.createElement("div");
            message.role = "status";
            message.textContent = "角色加载失败，请再次点击头像重试。";
            message.style.cssText = "position:absolute;left:50%;bottom:15%;transform:translateX(-50%);width:max-content;max-width:80%;padding:10px 16px;border-radius:18px;color:white;background:#211538ed;font-size:14px;pointer-events:none";
            canvas.parentElement.appendChild(message);
            actorError = message;
            setTimeout(() => message.remove(), 5000);
            throw error;
        } finally {
            clearTimeout(timer);
            queue.resume();
        }
    };
    config.takeViewerData = () => { const bytes = data; data = null; return bytes; };
    config.takeViewerFramework = () => framework;
    config.instantiateWasm = function(imports, receive) {
        WebAssembly.instantiate(module, imports)
            .then(instance => receive(instance, module))
            .catch(error => this.startupErrorHandler(error));
        return {};
    };
    const instance = await createUnityInstance(canvas, config, p => brandLoading.progress(.70 + .30 * p));
    cleanViewerCache(await cache, keep);
    return instance;
}
