window.Kraftresults = {
    showDialog: function (id) {
        const dialog = document.getElementById(id);
        if (dialog && !dialog.open) {
            if (!dialog._cancelHandler) {
                dialog._cancelHandler = function(e) {
                    if (dialog.querySelector('[aria-busy="true"]')) {
                        e.preventDefault();
                    }
                };
                dialog.addEventListener('cancel', dialog._cancelHandler);
            }
            dialog._triggerElement = document.activeElement;
            dialog.showModal();
        }
    },
    selectInput: function (id) {
        const el = document.getElementById(id);
        if (el) { el.select(); }
    },
    setupAttemptInput: function (id) {
        const el = document.getElementById(id);
        if (!el) { return; }
        el.addEventListener('keydown', function (e) {
            if (e.key === 'Tab' || e.key === 'Enter') {
                e.preventDefault();
            }
        });
        el.select();
    },
    setupComboboxInput: function (id) {
        const el = document.getElementById(id);
        if (!el) { return; }
        // Arrow keys would move the caret. While the listbox is open, Escape only closes it:
        // default prevented keeps a type="search" input from clearing its text and tells the
        // document-level Escape listeners of the enclosing menu or drawer to ignore it.
        el.addEventListener('keydown', function (e) {
            const isOpen = el.getAttribute('aria-expanded') === 'true';
            if (e.key === 'ArrowDown' || e.key === 'ArrowUp' || (e.key === 'Escape' && isOpen)) {
                e.preventDefault();
            }
        });
    },
    closeDialog: function (id) {
        const dialog = document.getElementById(id);
        if (dialog && dialog.open) {
            const trigger = dialog._triggerElement;
            dialog.close();
            if (trigger && typeof trigger.focus === 'function') {
                trigger.focus();
            }
        }
    }
};
