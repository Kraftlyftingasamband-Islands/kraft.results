// Keys of the operator screen: space for the first button, G for "Gild", O for "Ógild", Enter to save a weight. They
// work while a weight field has focus and do nothing while another text field, a link or a dialog has it, or while the
// connection is lost; on a link the browser's own keys run, so Enter follows it. Ctrl+Z (Cmd+Z) is "Afturkalla" only outside text fields and dialogs, where the browser's own
// undo of the typing runs instead. A key held down acts once.
let page = null;
let root = null;

const actions = { " ": "primary", g: "good", o: "bad" };

function onKeyDown(event) {
    if (!page) {
        return;
    }

    const key = event.key.length === 1 ? event.key.toLowerCase() : event.key;
    const target = document.activeElement;

    if ((event.ctrlKey || event.metaKey) && !event.altKey && !event.shiftKey && key === "z") {
        if (target && (target.closest("dialog") || target.matches("input, textarea, select, [contenteditable=''], [contenteditable='true']"))) {
            return;
        }

        event.preventDefault();
        if (!event.repeat && !isOffline()) {
            page.invokeMethodAsync("PressAsync", "undo");
        }
        return;
    }

    if (event.ctrlKey || event.metaKey || event.altKey) {
        return;
    }

    const weightField = target instanceof HTMLInputElement && target.hasAttribute("data-weight") ? target : null;

    if (target && target.closest("dialog")) {
        return;
    }

    if (!weightField && target && target.matches("input, textarea, select, [contenteditable=''], [contenteditable='true'], a[href]")) {
        return;
    }

    if (key === "Enter" && weightField) {
        event.preventDefault();
        if (!event.repeat && !isOffline()) {
            page.invokeMethodAsync("SaveTypedWeightAsync", weightField.dataset.weight, weightField.value);
        }
        return;
    }

    const action = actions[key];

    if (!action) {
        return;
    }

    event.preventDefault();

    if (!event.repeat && !isOffline()) {
        page.invokeMethodAsync("PressAsync", action);
    }
}

function isOffline() {
    return !root || root.classList.contains("op-root--off") || root.hasAttribute("data-circuit-off");
}

export function attach(dotNetPage, element) {
    page = dotNetPage;
    root = element;
    document.addEventListener("keydown", onKeyDown);
}

export function detach() {
    document.removeEventListener("keydown", onKeyDown);
    page = null;
    root = null;
}

// After the meet bar opened another platform, by mouse or by Enter, focus leaves the bar so the keys act at once.
export function leaveBar() {
    const active = document.activeElement;
    if (active instanceof HTMLElement && active.closest("nav.meet-bar")) {
        active.blur();
    }
}

// Focuses the first next-weight field of a lifter, whose key starts with the participation id.
export function focusWeight(prefix) {
    const field = document.querySelector(`input[data-weight^="${prefix}"]`);
    if (field) {
        field.focus();
        field.select();
    }
}

// "Prenta röð": prints only the order sheet, on A4. The rules reach the layout outside the page, so they are global.
export function printOrder() {
    if (!document.getElementById("op-print-style")) {
        const style = document.createElement("style");
        style.id = "op-print-style";
        style.textContent = "@media print { @page { size: A4; margin: 15mm; } body * { visibility: hidden !important; } "
            + ".op-print, .op-print * { visibility: visible !important; } "
            + ".op-print { display: block !important; position: absolute; inset: 0 auto auto 0; width: 100%; } }";
        document.head.appendChild(style);
    }

    window.print();
}
