// Keys and focus of the weigh-in form. In a field, Enter goes to the next one and Shift+Enter to the previous one;
// Enter in the last field, and Ctrl+Enter or Cmd+Enter in any, saves. They run in the browser, as the page renders on
// the server and a key handled there would cost a round trip.
export function attach(root) {
    // A save is running from the submit until the page has counted its answer.
    const isSaving = (form) => form.submittedAt === form.dataset.answered;

    function focusOn(element) {
        element?.focus();
    }

    function focusField(field) {
        field.focus();
        field.select();
        field.closest("form").scrollIntoView({ block: "nearest" });
    }

    // The fields are bound on change, which has not fired yet for the one in focus. The page handles the two events in
    // the order they are sent.
    function save(field) {
        field.dispatchEvent(new Event("change", { bubbles: true }));
        field.form.requestSubmit();
    }

    function onSubmit(event) {
        event.target.submittedAt = event.target.dataset.answered;
    }

    function onKeyDown(event) {
        if (event.key !== "Enter" || event.isComposing) {
            return;
        }

        // A key held down acts once, on a button too.
        const form = event.target.closest("form");
        if (event.repeat || (form && isSaving(form))) {
            event.preventDefault();
            return;
        }

        // Enter on a button is left to the browser.
        if (!event.target.matches("[data-wi-field]")) {
            return;
        }

        event.preventDefault();
        if (event.ctrlKey || event.metaKey) {
            save(event.target);
            return;
        }

        const fields = [...form.querySelectorAll("[data-wi-field]")];
        const next = fields[fields.indexOf(event.target) + (event.shiftKey ? -1 : 1)];
        if (next) {
            focusField(next);
        } else if (!event.shiftKey) {
            save(event.target);
        }
    }

    root.addEventListener("keydown", onKeyDown, true);
    root.addEventListener("submit", onSubmit, true);

    return {
        focusField: (name) => {
            const field = root.querySelector(`[data-wi-field="${name}"]`);
            if (field) {
                focusField(field);
            }
        },
        focusRow: (slug) => focusOn(root.querySelector(`[data-wi-row="${CSS.escape(slug)}"]`)),
        focusGroup: () => focusOn(root.querySelector(".wi-groups [aria-pressed='true']")),
        dispose: () => {
            root.removeEventListener("keydown", onKeyDown, true);
            root.removeEventListener("submit", onSubmit, true);
        },
    };
}
