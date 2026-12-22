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
    // Scrolls only the list sideways so the page keeps its vertical position.
    scrollTimeline: function (list) {
        if (!list) { return; }
        const selected = list.querySelector('[aria-current="page"]');
        if (!selected) {
            list.scrollLeft = list.scrollWidth;
            return;
        }
        const listRect = list.getBoundingClientRect();
        const selectedRect = selected.getBoundingClientRect();
        if (selectedRect.left < listRect.left || selectedRect.right > listRect.right) {
            list.scrollLeft += selectedRect.left - listRect.left - (listRect.width - selectedRect.width) / 2;
        }
    },
    revealPressed: function (container) {
        // Scrolls a sideways strip so its pressed button is in view, without scrolling the page.
        // Waits for web fonts, which change the buttons' widths.
        if (!container) { return; }
        document.fonts.ready.then(function () {
            const pressed = container.querySelector('[aria-pressed="true"]');
            if (!pressed) { return; }
            // The strip is positioned, so offsetLeft is measured from its padding edge.
            const start = pressed.offsetLeft;
            const end = start + pressed.offsetWidth;
            if (start < container.scrollLeft || end > container.scrollLeft + container.clientWidth) {
                container.scrollLeft = start - (container.clientWidth - pressed.offsetWidth) / 2;
            }
        });
    },
    revealCurrent: function (strip) {
        // Centres the current photo in the viewer's sideways strip, without scrolling the page.
        if (!strip) { return; }
        const current = strip.querySelector('[aria-current="true"]');
        if (!current) { return; }
        strip.scrollLeft = current.offsetLeft - strip.offsetLeft - (strip.clientWidth - current.offsetWidth) / 2;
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
