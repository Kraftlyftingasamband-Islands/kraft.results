// Keys of the operator screen: space for the first button, G for "Gild", O for "Ógild", Enter to save a weight. They
// work while a weight field has focus and do nothing while another text field or a dialog has it, or while the
// connection is lost. A key held down acts once.
let page = null;
let root = null;

const actions = { " ": "primary", g: "good", o: "bad" };

function onKeyDown(event) {
    if (!page || event.ctrlKey || event.metaKey || event.altKey) {
        return;
    }

    const key = event.key.length === 1 ? event.key.toLowerCase() : event.key;
    const target = document.activeElement;
    const weightField = target instanceof HTMLInputElement && target.hasAttribute("data-weight") ? target : null;

    if (target && target.closest("dialog")) {
        return;
    }

    if (!weightField && target && target.matches("input, textarea, select, [contenteditable=''], [contenteditable='true']")) {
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

// Focuses the first next-weight field of a lifter, whose key starts with the participation id.
export function focusWeight(prefix) {
    const field = document.querySelector(`input[data-weight^="${prefix}"]`);
    if (field) {
        field.focus();
        field.select();
    }
}
