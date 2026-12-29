// Keys of the operator screen: space for the first button, G for "Gild", O for "Ógild", Enter to save a weight. They
// work while a weight field has focus and do nothing while another text field, a link or a dialog has it, or while the
// connection is lost; on a link the browser's own keys run, so Enter follows it. In the correction dialog Enter alone
// works, in its attempt and opener fields, and saves the field in focus. Escape closes the table's open weight
// field. Ctrl+Z (Cmd+Z) is "Afturkalla" outside dialogs and text fields, and in a weight field nothing has been typed in
// since it appeared; once typed in, the browser's own undo of the typing runs for as long as the field is there.
// A key held down acts once.
let page = null;
let root = null;

// The weight fields typed in since they appeared; a new field is a new element, so it starts untouched.
const typedIn = new WeakSet();

function onInput(event) {
    if (event.target instanceof HTMLInputElement && event.target.hasAttribute("data-weight")) {
        typedIn.add(event.target);
    }
}

const actions = { " ": "primary", g: "good", o: "bad" };

function onKeyDown(event) {
    if (!page) {
        return;
    }

    const key = event.key.length === 1 ? event.key.toLowerCase() : event.key;
    const target = document.activeElement;

    if ((event.ctrlKey || event.metaKey) && !event.altKey && !event.shiftKey && key === "z") {
        const untouchedWeight = target instanceof HTMLInputElement && target.hasAttribute("data-weight") && !typedIn.has(target);

        if (target && !untouchedWeight && (target.closest("dialog") || target.matches("input, textarea, select, [contenteditable=''], [contenteditable='true']"))) {
            return;
        }

        if (target && untouchedWeight && target.closest("dialog")) {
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
        // The dialog takes only Enter, in its attempt and opener fields.
        if (key === "Enter" && target instanceof HTMLInputElement && target.hasAttribute("data-dialog-weight")) {
            event.preventDefault();
            if (!event.repeat && !isOffline()) {
                page.invokeMethodAsync("SaveDialogWeightAsync", target.dataset.dialogWeight, target.value);
            }
        }
        return;
    }

    if (!weightField && target && target.matches("input, textarea, select, [contenteditable=''], [contenteditable='true'], a[href]")) {
        return;
    }

    if (key === "Enter" && event.repeat && target instanceof HTMLButtonElement && target.hasAttribute("data-weight-cell")) {
        event.preventDefault();
        return;
    }

    if (key === "Escape" && weightField && weightField.hasAttribute("data-table-weight")) {
        event.preventDefault();
        if (!isOffline()) {
            page.invokeMethodAsync("CancelTableWeightAsync", weightField.dataset.weight);
        }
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
    // Capture runs before the layout's document listeners, whose Escape moves focus to the user menu unless the key
    // was already handled.
    document.addEventListener("keydown", onKeyDown, true);
    document.addEventListener("input", onInput, true);
}

export function detach() {
    document.removeEventListener("keydown", onKeyDown, true);
    document.removeEventListener("input", onInput, true);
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

// Focuses and selects the table's open weight field.
export function focusField(key) {
    const field = document.querySelector(`input[data-table-weight][data-weight="${key}"]`);
    if (field) {
        field.focus();
        field.select();
    }
}

// Focuses the table button of a weight, when it is still there.
export function focusCell(key) {
    const button = document.querySelector(`button[data-weight-cell="${key}"]`);
    if (button) {
        button.focus();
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
