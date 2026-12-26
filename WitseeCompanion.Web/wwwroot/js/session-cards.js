const previews = document.querySelectorAll("[data-preview-url]");
const visible = new Set();
const maxConcurrent = 3;
let active = 0;

function makeBallItem(name, photoUrl, color) {
    const row = document.createElement("li");
    row.className = "ball-preview";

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

    const label = document.createElement("span");
    label.textContent = name;
    row.append(picture, label);
    return row;
}

async function enrich(preview) {
    try {
        const response = await fetch(preview.dataset.previewUrl, {
            headers: { Accept: "application/json" }
        });
        if (!response.ok || response.redirected) {
            throw new Error("Ball details unavailable");
        }

        const balls = await response.json();
        preview.replaceChildren(...balls.map(ball => makeBallItem(ball.name, ball.photoUrl, ball.color)));
    } catch {
        preview.replaceChildren(makeBallItem("Ball details unavailable"));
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
