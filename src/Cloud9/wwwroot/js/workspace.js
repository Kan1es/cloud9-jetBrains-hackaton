document.addEventListener("keydown", event => {
    const play = document.getElementById("toggle-playback");
    if (!play || event.defaultPrevented || event.ctrlKey || event.altKey || event.metaKey ||
        document.querySelector("dialog[open]") || event.target.isContentEditable ||
        event.target.closest("input, textarea, select, button, a, [role=textbox], [data-map-viewport]")) return;
    if (event.code === "Space") {
        event.preventDefault();
        if (!event.repeat) play.click();
    } else if (event.key === "ArrowLeft" || event.key === "ArrowRight") {
        event.preventDefault();
        const slider = document.querySelector('input[aria-label="Replay time"]');
        slider.valueAsNumber += event.key === "ArrowRight" ? 5000 : -5000;
        slider.dispatchEvent(new Event("input", { bubbles: true }));
    } else if (event.key === "[" || event.key === "]") {
        event.preventDefault();
        const speed = document.querySelector('select[aria-label="Playback speed"]');
        const index = speed.selectedIndex + (event.key === "]" ? 1 : -1);
        speed.selectedIndex = Math.max(0, Math.min(speed.length - 1, index));
        speed.dispatchEvent(new Event("change", { bubbles: true }));
    }
});

window.stratCommands = function () {
    const dialog = document.querySelector("#commands");
    if (!dialog) return;
    const search = dialog.querySelector("input");
    const links = [...dialog.querySelectorAll("a")];
    search.oninput = () => {
        for (const link of links) {
            link.hidden = !link.textContent.toLowerCase().includes(search.value.trim().toLowerCase());
        }
    };
    search.value = "";
    search.oninput();
    dialog.onclick = event => {
        if (event.target.closest("a")) dialog.close();
    };
    dialog.onkeydown = event => {
        const visible = links.filter(link => !link.hidden);
        if (!visible.length) return;
        if (event.key === "Enter" && event.target === search) {
            event.preventDefault();
            visible[0].click();
        }
        if (["ArrowDown", "ArrowUp"].includes(event.key)) {
            event.preventDefault();
            const index = visible.indexOf(event.target);
            const next = event.key === "ArrowDown" ? index + 1 : (index <= 0 ? visible.length - 1 : index - 1);
            visible[next % visible.length].focus();
        }
    };
    dialog.showModal();
    search.focus();
};

document.addEventListener("keydown", event => {
    if ((event.ctrlKey || event.metaKey) && event.key.toLowerCase() === "k") {
        event.preventDefault();
        window.stratCommands();
    }
});
