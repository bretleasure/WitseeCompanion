const previews = document.querySelectorAll("[data-preview-url]");
const visible = new Set();
const maxConcurrent = 3;
const maxBallPreviews = 2;
let active = 0;

function hiddenLabel(name) {
    const label = document.createElement("span");
    label.className = "visually-hidden";
    label.textContent = name;
    return label;
}

function makeBallItem(name, photoUrl, color) {
    const row = document.createElement("li");
    row.title = name;

    const picture = document.createElement(photoUrl ? "img" : "span");
    if (photoUrl) {
        picture.className = "ball-thumbnail";
        picture.src = photoUrl;
        picture.alt = "";
        picture.loading = "lazy";
    } else {
        picture.className = "ball-placeholder";
        if (color) picture.dataset.ballColor = color;
        picture.setAttribute("aria-hidden", "true");
    }

    row.append(picture, hiddenLabel(name));
    return row;
}

function showBalls(ballPreview, balls) {
    const items = balls.slice(0, maxBallPreviews).map(ball => makeBallItem(ball.name, ball.photoUrl, ball.color));
    const remaining = balls.slice(maxBallPreviews);
    if (remaining.length) {
        const more = document.createElement("li");
        const count = document.createElement("span");
        const names = remaining.map(ball => ball.name).join(", ");
        more.className = "session-preview-more";
        more.title = names;
        count.textContent = `+${remaining.length}`;
        count.setAttribute("aria-hidden", "true");
        more.append(count, hiddenLabel(names));
        items.push(more);
    }
    ballPreview.replaceChildren(...items);
}

function showStats(card, stats) {
    const byKey = new Map(stats.map(stat => [stat.key, stat]));
    for (const item of card.querySelectorAll("[data-session-stat]")) {
        const stat = byKey.get(item.dataset.sessionStat);
        if (stat?.value == null) continue;

        const value = item.querySelector("dd");
        value.textContent = stat.value;
        if (stat.unit) {
            const unit = document.createElement("span");
            unit.className = "session-card-unit";
            unit.textContent = stat.unit;
            value.append(" ", unit);
        }
    }
}

async function enrich(card) {
    const ballPreview = card.querySelector("[data-ball-preview]");
    try {
        const response = await fetch(card.dataset.previewUrl, {
            headers: { Accept: "application/json" }
        });
        if (!response.ok || response.redirected) {
            throw new Error("Ball details unavailable");
        }

        const preview = await response.json();
        showStats(card, preview.stats);
        showBalls(ballPreview, preview.balls);
    } catch {
        ballPreview.replaceChildren(makeBallItem("Ball details unavailable"));
    }
}

function loadVisible() {
    for (const preview of visible) {
        if (active >= maxConcurrent) {
            break;
        }

        visible.delete(preview);
        observer.unobserve(preview);
        active++;

        enrich(preview).finally(() => {
            active--;
            loadVisible();
        });
    }
}

const observer = new IntersectionObserver(entries => {
    for (const entry of entries) {
        if (entry.isIntersecting) {
            visible.add(entry.target);
        } else {
            visible.delete(entry.target);
        }
    }

    loadVisible();
});

for (const preview of previews) {
    observer.observe(preview);
}
