function formatFeetAndInches(value) {
    const partsPerInch = 16;
    const partsPerFoot = partsPerInch * 12;
    const totalParts = Math.round(Math.abs(value) * partsPerFoot);
    const feet = Math.floor(totalParts / partsPerFoot);
    const parts = totalParts % partsPerFoot;
    const inches = Math.floor(parts / partsPerInch);
    let numerator = parts % partsPerInch;
    let denominator = partsPerInch;
    while (numerator > 0 && numerator % 2 === 0) {
        numerator /= 2;
        denominator /= 2;
    }
    let inchText = String(inches);
    if (numerator > 0) {
        const fraction = `${numerator}/${denominator}`;
        inchText = inches > 0 ? `${inches}-${fraction}` : fraction;
    }

    const feetText = feet > 0 ? `${feet}' ` : "";
    const sign = value < 0 && totalParts > 0 ? "-" : "";
    return `${sign}${feetText}${inchText}"`;
}

function drawChart(panel) {
    const canvas = panel?.querySelector("canvas");
    if (!canvas) return;

    const points = [...panel.querySelectorAll("[data-point-label]")].map(row => ({
        label: row.dataset.pointLabel,
        value: row.dataset.pointValue ? Number(row.dataset.pointValue) : null
    }));
    const values = points.map(point => point.value).filter(Number.isFinite);
    if (!values.length) return;

    const width = canvas.clientWidth;
    const height = canvas.clientHeight;
    if (width < 100 || height < 80) return;

    const scale = window.devicePixelRatio || 1;
    canvas.width = Math.round(width * scale);
    canvas.height = Math.round(height * scale);
    const context = canvas.getContext("2d");
    if (!context) return;
    context.scale(scale, scale);

    const colors = getComputedStyle(panel);
    const seriesColor = colors.getPropertyValue("--highlight").trim();
    const ink = colors.getPropertyValue("--muted-text").trim();
    const border = colors.getPropertyValue("--border").trim();
    const formatTick = canvas.dataset.feetAndInches === "true"
        ? formatFeetAndInches
        : new Intl.NumberFormat(undefined, { maximumFractionDigits: 2 }).format;
    let min = values[0];
    let max = min;
    for (const value of values) {
        min = Math.min(min, value);
        max = Math.max(max, value);
    }
    if (min === max) {
        const pad = Math.max(1, Math.abs(min) * 0.1);
        min -= pad;
        max += pad;
    }

    context.font = "12px system-ui";
    const tickLabels = Array.from({ length: 5 }, (_, tick) => formatTick(min + (max - min) * tick / 4));
    const tickWidth = Math.max(...tickLabels.map(label => context.measureText(label).width));
    const left = Math.min(width * 0.3, tickWidth + 12);
    const right = width - 12;
    const top = 12;
    const bottom = height - 28;
    const x = index => points.length === 1 ? (left + right) / 2 : left + (right - left) * index / (points.length - 1);
    const y = value => bottom - (bottom - top) * ((value - min) / (max - min));

    context.textBaseline = "middle";
    context.fillStyle = ink;
    context.strokeStyle = border;
    for (let tick = 0; tick <= 4; tick++) {
        const lineY = bottom - (bottom - top) * tick / 4;
        context.globalAlpha = 0.45;
        context.beginPath();
        context.moveTo(left, lineY);
        context.lineTo(right, lineY);
        context.stroke();
        context.globalAlpha = 1;
        context.textAlign = "right";
        context.fillText(tickLabels[tick], left - 6, lineY, left - 6);
    }

    context.globalAlpha = 1;
    context.textAlign = "left";
    context.fillText(points[0].label, left, height - 10, (right - left) / 2);
    if (points.length > 1) {
        context.textAlign = "right";
        context.fillText(points.at(-1).label, right, height - 10, (right - left) / 2);
    }

    context.strokeStyle = seriesColor;
    context.fillStyle = seriesColor;
    context.lineWidth = 2;
    context.lineJoin = "round";
    context.beginPath();
    let continuing = false;
    points.forEach((point, index) => {
        if (!Number.isFinite(point.value)) {
            continuing = false;
            return;
        }

        if (continuing) context.lineTo(x(index), y(point.value));
        else context.moveTo(x(index), y(point.value));
        continuing = true;
    });
    context.stroke();

    points.forEach((point, index) => {
        if (!Number.isFinite(point.value)) return;
        context.beginPath();
        context.arc(x(index), y(point.value), points.length > 50 ? 2 : 3, 0, 2 * Math.PI);
        context.fill();
    });
}

function initializeDashboard(dashboard) {
    const select = dashboard.querySelector("[data-baseline-select]");
    if (!select) return;

    const panels = [...dashboard.querySelectorAll("[data-baseline-metric]")];
    let active;
    function update() {
        for (const panel of panels) {
            panel.hidden = panel.dataset.baselineMetric !== select.value;
            if (!panel.hidden) active = panel;
        }
        drawChart(active);
    }

    select.addEventListener("change", update);
    if (typeof ResizeObserver === "function") {
        new ResizeObserver(() => drawChart(active)).observe(dashboard);
    } else {
        window.addEventListener("resize", () => drawChart(active));
    }

    update();
}

document.querySelectorAll("[data-baseline-dashboard]").forEach(initializeDashboard);

const placeholder = document.querySelector("[data-baseline-url]");
if (placeholder) {
    fetch(placeholder.dataset.baselineUrl)
        .then(response => {
            if (!response.ok || response.redirected) throw new Error("Baseline unavailable");
            return response.text();
        })
        .then(html => {
            placeholder.innerHTML = html;
            const dashboard = placeholder.querySelector("[data-baseline-dashboard]");
            if (dashboard) initializeDashboard(dashboard);
        })
        .catch(() => {
            placeholder.querySelector("[role=status]").textContent = "The baseline could not load. Try refreshing this page.";
        });
}
