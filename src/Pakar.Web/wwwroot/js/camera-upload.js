// Send the browser's File directly so large recordings do not pass through WebAssembly memory.
export async function upload(input, method, url, token) {
    const file = input.files[0];
    if (!file) {
        return { status: 400, body: "Choose a video file." };
    }

    const response = await fetch(url, {
        method,
        headers: {
            Authorization: `Bearer ${token}`,
            "Content-Type": "application/octet-stream",
        },
        body: file,
    });

    return { status: response.status, body: await response.text() };
}
