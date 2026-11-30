// Playback for the admin video monitor. Each tile has a key; its recording is fetched with the admin token
// (or picked on this computer) and played from a temporary browser address.
const loads = new Map();

export async function toggleFullscreen(tile) {
    try {
        if (document.fullscreenElement === tile) {
            await document.exitFullscreen();
        } else if (document.fullscreenEnabled) {
            await tile.requestFullscreen();
        } else {
            return false;
        }
        return true;
    } catch {
        return false;
    }
}

/** Fetches the server recording and shows its first frame. Returns the HTTP status (0 when cancelled). */
export async function load(key, video, url, token) {
    const state = reset(key, video);
    try {
        const response = await fetch(url, {
            signal: state.controller.signal,
            credentials: 'omit',
            headers: { Authorization: 'Bearer ' + token }
        });
        if (!response.ok) return response.status;
        const blob = await response.blob();
        if (state.controller.signal.aborted) return 0;
        await show(state, URL.createObjectURL(blob));
        return response.status;
    } catch (error) {
        if (error.name === 'AbortError') return 0;
        throw error;
    }
}

/** Plays a video file picked on this computer instead. Nothing is uploaded. Returns its name and size. */
export async function useLocalFile(key, video, input) {
    const file = input.files && input.files[0];
    if (!file) return null;
    const state = reset(key, video);
    await show(state, URL.createObjectURL(file));
    input.value = '';
    return { name: file.name, size: file.size };
}

/** Width and height of the current recording in pixels, or [0, 0] before it is known. */
export function size(video) {
    return [video.videoWidth || 0, video.videoHeight || 0];
}

/** Starts playback; returns false when the browser blocks it. */
export async function play(video) {
    try {
        await video.play();
        return true;
    } catch {
        return false;
    }
}

export function pause(video) {
    video.pause();
}

export function stop(video) {
    video.pause();
    if (video.readyState > 0) video.currentTime = 0;
}

export function release(key) {
    const state = loads.get(key);
    if (!state) return;
    const { video } = state;
    state.controller.abort();
    video.pause();
    video.removeAttribute('src');
    video.load();
    if (state.objectUrl) URL.revokeObjectURL(state.objectUrl);
    loads.delete(key);
}

function reset(key, video) {
    release(key);
    const state = { video, controller: new AbortController(), objectUrl: null };
    loads.set(key, state);
    return state;
}

// Sets the source and waits until the size of the video is known, so overlays can be drawn on it.
function show(state, objectUrl) {
    const { video } = state;
    state.objectUrl = objectUrl;
    video.muted = true;
    return new Promise(resolve => {
        const done = () => {
            video.removeEventListener('loadedmetadata', done);
            video.removeEventListener('error', done);
            resolve();
        };
        video.addEventListener('loadedmetadata', done);
        video.addEventListener('error', done);
        video.src = objectUrl;
    });
}
