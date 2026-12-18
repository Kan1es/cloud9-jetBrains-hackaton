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
