// Keys of "Statíf". Enter and Shift+Enter go along the path of heights and position, up and down keep the setting and
// change the lifter. They run in the browser, as the page renders on the server and a key handled there would cost a
// round trip. Keys 1-4, left and right on the pictures stay with RackPositionChoice.razor.js. The search box sends its
// keys to the page with the text it holds.
const path = ["SquatRackHeight", "SquatRackPosition", "BenchRackHeight", "BenchSafetyHeight"];

const controlOf = (field) =>
    field.querySelector("[role=radio][tabindex='0']") ?? field.querySelector("input:checked") ?? field.querySelector("input");

function focusOn(field) {
    const control = controlOf(field);
    control.focus({ preventScroll: true });
    if (control.matches(".rk-input")) {
        control.select();
    }
    control.scrollIntoView({ block: "nearest" });
}

export function attach(root, page) {
    const onPath = (field) => path.includes(field.dataset.rackSetting);

    function onSearchKey(event) {
        const isOpen = event.target.getAttribute("aria-expanded") === "true";
        const isEmpty = event.target.value.trim() === "";

        // Escape with the list closed is left to the browser and the menus around the page.
        if ((event.key === "Escape" && !isOpen) || !["Enter", "Escape", "ArrowDown", "ArrowUp"].includes(event.key)) {
            return;
        }

        event.preventDefault();
        if (!isEmpty && !(event.key === "Enter" && event.repeat)) {
            page.invokeMethodAsync("SearchKey", event.key, event.target.value);
        }
    }

    function onKeyDown(event) {
        if (event.ctrlKey || event.metaKey || event.altKey || event.isComposing) {
            return;
        }

        if (event.target.matches("[data-rack-search]")) {
            onSearchKey(event);
            return;
        }

        const field = event.target.closest("[data-rack-setting]");
        if (!field) {
            return;
        }

        if (event.key === "Enter") {
            event.preventDefault();
            if (event.repeat) {
                return;
            }

            const fields = [...root.querySelectorAll("[data-rack-setting]")];
            const at = fields.indexOf(field);
            const next = event.shiftKey ? fields.slice(0, at).findLast(onPath) : fields.slice(at + 1).find(onPath);
            if (next) {
                focusOn(next);
            } else if (event.target.matches(".rk-input")) {
                // With no field to go to, the key saves the field and the cursor stays in it.
                event.target.dispatchEvent(new Event("change", { bubbles: true }));
            }
            return;
        }

        // Taken before the browser moves the choice in the lift-off's radio buttons.
        if ((event.key === "ArrowDown" || event.key === "ArrowUp") && !event.shiftKey) {
            event.preventDefault();
            const same = [...root.querySelectorAll(`[data-rack-setting="${field.dataset.rackSetting}"]`)];
            const next = same[same.indexOf(field) + (event.key === "ArrowDown" ? 1 : -1)];
            if (next) {
                focusOn(next);
            }
        }
    }

    root.addEventListener("keydown", onKeyDown, true);

    return {
        // The lifter's first field.
        focusLifter: (slug) => {
            const field = root.querySelector(`[data-rack-lifter="${CSS.escape(slug)}"] [data-rack-setting]`);
            if (field) {
                focusOn(field);
            }
        },
        dispose: () => root.removeEventListener("keydown", onKeyDown, true),
    };
}
