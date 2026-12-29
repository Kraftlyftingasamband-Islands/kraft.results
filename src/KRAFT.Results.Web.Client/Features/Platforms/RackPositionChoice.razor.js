// Keys of one rack position choice, while one of its buttons has focus: 1-4 choose that position, and left and right the
// previous or next one, going round at the ends. A key clicks and focuses its button, so the choice reaches the page as a
// click does. Nothing moves while the page's own connection to the server is down, since the choice could not follow.
export function attach(group) {
    function onKeyDown(event) {
        if (event.ctrlKey || event.metaKey || event.altKey || group.closest("[data-circuit-off]")) {
            return;
        }

        const buttons = [...group.querySelectorAll("[role=radio]")];
        const current = buttons.indexOf(event.target);
        if (current < 0) {
            return;
        }

        let next = ["1", "2", "3", "4"].indexOf(event.key);
        if (event.key === "ArrowLeft") {
            next = (current + buttons.length - 1) % buttons.length;
        } else if (event.key === "ArrowRight") {
            next = (current + 1) % buttons.length;
        }

        if (next < 0) {
            return;
        }

        event.preventDefault();
        buttons[next].click();
        buttons[next].focus();
    }

    group.addEventListener("keydown", onKeyDown);

    return {
        dispose: () => group.removeEventListener("keydown", onKeyDown),
    };
}
