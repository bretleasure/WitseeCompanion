function bounds(points, coordinate) {
    let min = points[0][coordinate];
    let max = min;
    for (const point of points) {
        min = Math.min(min, point[coordinate]);
        max = Math.max(max, point[coordinate]);
    }

    return { min, max };
}

function line(context, x1, y1, x2, y2) {
    context.beginPath();
    context.moveTo(x1, y1);
    context.lineTo(x2, y2);
    context.stroke();
}

function path(context, points, x, y, coordinate, color) {
    if (!points.length) return;

    context.strokeStyle = color;
    context.lineWidth = 2.75;
    context.lineJoin = "round";
    context.lineCap = "round";
    context.beginPath();
    context.moveTo(x(points[0].downLane), y(points[0][coordinate]));
    for (const point of points.slice(1)) {
        context.lineTo(x(point.downLane), y(point[coordinate]));
    }
    context.stroke();
}

function marker(context, x, y, radius, color, outline) {
    context.fillStyle = color;
    context.strokeStyle = outline;
    context.lineWidth = 1.5;
    context.beginPath();
    context.arc(x, y, radius, 0, 2 * Math.PI);
    context.fill();
    context.stroke();
}

function drawTop(context, width, height, track, color) {
    const points = track.points.slice(track.release ?? 0);
    const distance = bounds(points, "downLane");
    const lateral = bounds(points, "lateral");
    const span = Math.max(Math.abs(lateral.min), Math.abs(lateral.max));
    const laneTop = 14;
    const laneBottom = height - 14;
    const laneCenter = height / 2;
    const laneHeight = laneBottom - laneTop;
    const left = 15;
    const right = width - 15;

    const x = value => left + (right - left) * (value - distance.min) / (distance.max - distance.min || 1);
    const y = value => laneCenter + value * laneHeight * 0.38 / (span || 1);

    context.fillStyle = color("--lane-gutter");
    context.fillRect(0, 6, width, height - 12);
    const wood = context.createLinearGradient(0, 0, width, 0);
    wood.addColorStop(0, color("--lane-wood"));
    wood.addColorStop(1, color("--lane-end"));
    context.fillStyle = wood;
    context.fillRect(0, laneTop, width, laneHeight);

    context.strokeStyle = color("--lane-board");
    context.lineWidth = 1;
    context.globalAlpha = 0.42;
    for (let board = 1; board < 12; board++) {
        const position = laneTop + laneHeight * board / 12;
        line(context, 0, position, width, position);
    }

    context.globalAlpha = 0.75;
    context.setLineDash([4, 6]);
    line(context, left, laneCenter, right, laneCenter);
    context.setLineDash([]);
    context.globalAlpha = 1;

    const ball = color("--trajectory-ball");
    const first = points[0];
    const last = points.at(-1);
    path(context, points, x, y, "lateral", ball);
    marker(context, x(first.downLane), y(first.lateral), 3.5, color("--lane-end"), ball);
    marker(context, x(last.downLane), y(last.lateral), 6, ball, color("--lane-end"));
}

function sideDistanceScale(distance, pivot, left, right) {
    const span = distance.max - distance.min;
    const fraction = (pivot - distance.min) / span;
    if (fraction > 0 && fraction < 0.45) {
        const divider = left + (right - left) * 0.55;
        return {
            expanded: true,
            x: value => value <= pivot
                ? left + (divider - left) * (value - distance.min) / (pivot - distance.min)
                : divider + (right - divider) * (value - pivot) / (distance.max - pivot)
        };
    }

    return { expanded: false, x: value => left + (right - left) * (value - distance.min) / (span || 1) };
}

function drawSide(context, width, height, track, color) {
    const points = track.points;
    const distance = bounds(points, "downLane");
    const vertical = bounds(points, "height");
    const left = 17;
    const right = width - 17;
    const top = 17;
    const bottom = height - 29;
    const minimum = Math.min(0, vertical.min);
    const maximum = Math.max(0, vertical.max);
    const y = value => bottom - (bottom - top) * (value - minimum) / (maximum - minimum || 1);
    const pivot = points[track.rollStart ?? track.firstContact]?.downLane;
    const { x, expanded } = sideDistanceScale(distance, pivot, left, right);

    if (track.firstContact !== null) {
        const floor = y(0);
        context.fillStyle = color("--lane-wood");
        context.fillRect(0, floor, width, 8);
        context.strokeStyle = color("--lane-board");
        context.lineWidth = 1.5;
        line(context, 0, floor, width, floor);
    }

    if (expanded) {
        context.strokeStyle = color("--muted-text");
        context.lineWidth = 1;
        context.globalAlpha = 0.5;
        context.setLineDash([3, 5]);
        line(context, x(pivot), top, x(pivot), height - 9);
        context.setLineDash([]);
        context.globalAlpha = 1;
    }

    const ball = color("--trajectory-ball");
    const loft = color("--trajectory-loft");
    const outline = color("--panel-background");
    if (track.release !== null && track.firstContact !== null) {
        path(context, points.slice(0, track.release + 1), x, y, "height", ball);
        path(context, points.slice(track.release, track.firstContact + 1), x, y, "height", loft);
        path(context, points.slice(track.firstContact), x, y, "height", ball);

        const release = x(points[track.release].downLane);
        const contact = x(points[track.firstContact].downLane);
        const bracket = height - 11;
        context.strokeStyle = loft;
        context.lineWidth = 1.4;
        line(context, release, bracket, contact, bracket);
        line(context, release, bracket - 4, release, bracket + 4);
        line(context, contact, bracket - 4, contact, bracket + 4);
    } else {
        path(context, points, x, y, "height", ball);
    }

    for (const index of [track.swingPeak, track.release, track.firstContact, track.rollStart]) {
        if (index === null) continue;

        const point = points[index];
        const fill = index === track.release || index === track.firstContact ? loft : ball;
        marker(context, x(point.downLane), y(point.height), 4, fill, outline);
    }

    const last = points.at(-1);
    marker(context, x(last.downLane), y(last.height), 5.5, ball, outline);
    return expanded;
}

function draw(canvas, track) {
    const { clientWidth: width, clientHeight: height } = canvas;
    if (width < 100 || height < 80) return false;

    const scale = window.devicePixelRatio || 1;
    canvas.width = Math.round(width * scale);
    canvas.height = Math.round(height * scale);
    const context = canvas.getContext("2d");
    if (!context) return false;

    context.scale(scale, scale);
    const style = getComputedStyle(canvas);
    const color = property => style.getPropertyValue(property).trim();
    if (canvas.dataset.trajectoryView === "side") {
        return drawSide(context, width, height, track, color);
    }

    drawTop(context, width, height, track, color);
    return false;
}

for (const section of document.querySelectorAll("[data-trajectory]")) {
    const track = JSON.parse(section.dataset.trajectory);
    const canvases = section.querySelectorAll("[data-trajectory-view]");
    const expansionNote = section.querySelector("[data-expanded-release]");
    const redraw = () => {
        let expanded = false;
        for (const canvas of canvases) {
            expanded = draw(canvas, track) || expanded;
        }

        expansionNote.hidden = !expanded;
    };

    if (typeof ResizeObserver === "function") {
        new ResizeObserver(redraw).observe(section);
    } else {
        window.addEventListener("resize", redraw);
    }

    matchMedia("(prefers-color-scheme: dark)").addEventListener("change", redraw);
    redraw();
}
