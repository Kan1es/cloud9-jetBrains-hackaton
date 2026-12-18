// Each cast contributes a Gaussian kernel in artwork pixels, independent of viewport zoom.
export function draw(canvas, points, aspect) {
    const width = canvas.width = Math.round(512 * Math.min(1, aspect));
    const height = canvas.height = Math.round(512 * Math.min(1, 1 / aspect));
    const density = new Float32Array(width * height);
    const sigma = Math.min(width, height) * 0.045;
    const radius = Math.ceil(3 * sigma);
    let peak = 0;

    for (const point of points) {
        const cx = point.x * width - 0.5;
        const cy = point.y * height - 0.5;
        const left = Math.max(0, Math.ceil(cx - radius));
        const top = Math.max(0, Math.ceil(cy - radius));
        for (let y = top; y <= cy + radius && y < height; y++) {
            for (let x = left; x <= cx + radius && x < width; x++) {
                const distanceSquared = (x - cx) ** 2 + (y - cy) ** 2;
                const index = y * width + x;
                density[index] += Math.exp(-distanceSquared / (2 * sigma ** 2));
                peak = Math.max(peak, density[index]);
            }
        }
    }
    if (!peak) return;

    const context = canvas.getContext("2d");
    const image = context.createImageData(width, height);
    const colors = getComputedStyle(canvas).getPropertyValue("--density-colors").trim().split(",");
    const strip = document.createElement("canvas").getContext("2d");
    const ramp = strip.createLinearGradient(0, 0, 256, 0);
    colors.forEach((color, i) => ramp.addColorStop(i / (colors.length - 1), color.trim()));
    strip.fillStyle = ramp;
    strip.fillRect(0, 0, 256, 1);
    const palette = strip.getImageData(0, 0, 256, 1).data;
    for (let i = 0; i < density.length; i++) {
        const offset = Math.round(255 * density[i] / peak) * 4;
        if (offset) image.data.set(palette.subarray(offset, offset + 4), i * 4);
    }
    context.putImageData(image, 0, 0);
}
