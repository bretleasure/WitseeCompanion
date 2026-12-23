function range(values, includeZero) {
    let min = includeZero ? 0 : values[0];
    let max = min;
    for (const value of values) {
        min = Math.min(value, min);
        max = Math.max(value, max);
    }

    const padding = (max - min) * 0.08 || 0.1;
    return { min: min - padding, max: max + padding };
}

function drawTrajectory(canvas, points, distanceRange) {
    const { clientWidth: width, clientHeight: height } = canvas;
    if (width < 100 || height < 80) return;

    const scale = window.devicePixelRatio || 1;
    canvas.width = Math.round(width * scale);
    canvas.height = Math.round(height * scale);
    const context = canvas.getContext("2d");
    if (!context) return;

    const coordinate = canvas.dataset.trajectoryAxis;
    const verticalRange = range(points.map(point => point[coordinate]), true);
    const color = getComputedStyle(canvas);
    const ink = color.getPropertyValue("--muted-text").trim();
    const border = color.getPropertyValue("--border").trim();
    const accent = color.getPropertyValue("--accent").trim();
    const number = new Intl.NumberFormat(undefined, { maximumSignificantDigits: 4 });

    context.scale(scale, scale);
    context.font = "12px system-ui";
    const tickWidth = Math.max(
        context.measureText(number.format(verticalRange.min)).width,
        context.measureText(number.format(verticalRange.max)).width);
    const left = Math.min(tickWidth + 14, width * 0.25);
    const right = width - 18;
    const top = 10;
    const bottom = height - 25;

    const x = value => left + (right - left) * (value - distanceRange.min) / (distanceRange.max - distanceRange.min);
    const y = value => bottom - (bottom - top) * (value - verticalRange.min) / (verticalRange.max - verticalRange.min);
    const horizontalTicks = width < 350 ? 2 : 4;
    const verticalTicks = 4;

    context.fillStyle = ink;
    context.strokeStyle = border;
    context.textBaseline = "middle";
    context.textAlign = "right";
    for (let tick = 0; tick <= verticalTicks; tick++) {
        const value = verticalRange.min + (verticalRange.max - verticalRange.min) * tick / verticalTicks;
        const position = y(value);
        context.beginPath();
        context.moveTo(left, position);
        context.lineTo(right, position);
        context.stroke();
        context.fillText(number.format(value), left - 5, position, left - 5);
    }

    context.textAlign = "center";
    for (let tick = 0; tick <= horizontalTicks; tick++) {
        const value = distanceRange.min + (distanceRange.max - distanceRange.min) * tick / horizontalTicks;
        const position = x(value);
        context.beginPath();
        context.moveTo(position, top);
        context.lineTo(position, bottom);
        context.stroke();
        context.fillText(number.format(value), position, bottom + 13, (right - left) / horizontalTicks);
    }

    context.strokeStyle = accent;
    context.fillStyle = accent;
    context.lineWidth = 2.5;
    context.lineJoin = "round";
    context.beginPath();
    for (const point of points) {
        context.lineTo(x(point.downLane), y(point[coordinate]));
    }
    context.stroke();

    const release = points[0];
    context.beginPath();
    context.arc(x(release.downLane), y(release[coordinate]), 4, 0, 2 * Math.PI);
    context.fill();
}

for (const section of document.querySelectorAll("[data-trajectory]")) {
    const points = JSON.parse(section.dataset.trajectory);
    const distanceRange = range(points.map(point => point.downLane), false);
    const canvases = section.querySelectorAll("[data-trajectory-axis]");
    const redraw = () => canvases.forEach(canvas => drawTrajectory(canvas, points, distanceRange));

    if (typeof ResizeObserver === "function") {
        new ResizeObserver(redraw).observe(section);
    } else {
        window.addEventListener("resize", redraw);
    }

    matchMedia("(prefers-color-scheme: dark)").addEventListener("change", redraw);
    redraw();
}
