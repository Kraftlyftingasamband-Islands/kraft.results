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
    // The results entry page: typing, the minus toggle, the Gilt/Ógilt switch and moving between fields
    // stay in the browser. Blazor hears of a field through the attemptcommit event when it is left changed,
    // or when a key with no field to move to saves it.
    setupAttemptEntry: function (root) {
        if (!root || root._attemptEntry) { return; }
        root._attemptEntry = true;

        if (!window.Kraftresults._attemptCommitRegistered) {
            window.Kraftresults._attemptCommitRegistered = true;
            Blazor.registerCustomEventType('attemptcommit', {
                createEventArgs: function (e) {
                    return { value: e.target.value, good: e.target.dataset.good !== 'false' };
                }
            });
        }

        const isField = function (el) { return el && el.classList && el.classList.contains('attempt-input'); };
        const fields = function () { return Array.from(root.querySelectorAll('.attempt-input')); };
        const state = function (input) { return input.value + '|' + input.dataset.good; };
        // Writes a readable weight as DisplayFormat.AttemptWeight does: hundredths rounded half away from zero,
        // a comma and one or two decimals. Rounded on the digits, since binary floats would round 102.345 down.
        const formatWeight = function (text) {
            const match = /^(\d+)(?:[.,](\d+))?$/.exec(text.trim());
            if (!match) { return null; }
            const fraction = match[2] || '';
            let hundredths = BigInt(match[1] + (fraction + '00').slice(0, 2));
            if (fraction.length > 2 && fraction[2] >= '5') { hundredths += 1n; }
            if (hundredths === 0n) { return null; }
            const digits = hundredths.toString().padStart(3, '0');
            const decimals = digits.slice(-2);
            return digits.slice(0, -2) + ',' + (decimals[1] === '0' ? decimals[0] : decimals);
        };

        const pop = document.createElement('div');
        pop.className = 'attempt-pop';
        pop.innerHTML =
            '<p class="attempt-pop-note" hidden></p>' +
            '<div class="attempt-switch" role="group" aria-label="Dómur">' +
            '<button type="button" tabindex="-1" data-good="true">Gilt</button>' +
            '<button type="button" tabindex="-1" data-good="false">Ógilt</button>' +
            '</div>';
        const note = pop.querySelector('.attempt-pop-note');

        const paint = function (input) {
            const empty = input.value.trim() === '';
            const good = input.dataset.good !== 'false';
            input.classList.toggle('is-empty', empty);
            input.classList.toggle('is-good', !empty && good);
            input.classList.toggle('is-failed', !empty && !good);
            pop.querySelectorAll('[data-good]').forEach(function (b) {
                b.setAttribute('aria-pressed', String((b.dataset.good === 'true') === good));
            });
        };

        // Kept inside the viewport: a field at the edge of a phone screen would push it out.
        const place = function () {
            pop.style.setProperty('--attempt-pop-shift', '0px');
            const rect = pop.getBoundingClientRect();
            const margin = 8;
            let shift = 0;
            if (rect.left < margin) { shift = margin - rect.left; }
            else if (rect.right > window.innerWidth - margin) { shift = window.innerWidth - margin - rect.right; }
            pop.style.setProperty('--attempt-pop-shift', shift + 'px');
        };

        const setGood = function (input, good) {
            input.dataset.good = good ? 'true' : 'false';
            paint(input);
        };

        // Blazor renders the same value as before when only the format changed, so the field is formatted here.
        // The value sent becomes the committed one, so leaving the field unchanged afterwards sends nothing.
        const commit = function (input) {
            const formatted = formatWeight(input.value);
            if (formatted !== null) { input.value = formatted; }
            // A minus on a field left empty saves nothing, so a number typed on a later visit starts good.
            if (input.value.trim() === '') { setGood(input, true); }
            if (state(input) !== input._committed) {
                input.dispatchEvent(new Event('attemptcommit', { bubbles: true }));
            }
            input._committed = state(input);
        };

        // With no field to move to, the key saves the field and the cursor stays in it.
        const move = function (e, input, target) {
            e.preventDefault();
            if (!target) {
                commit(input);
                return;
            }
            target.focus();
            target.scrollIntoView({ block: 'nearest' });
        };

        root.addEventListener('focusin', function (e) {
            const input = e.target;
            if (!isField(input)) { return; }
            input._committed = state(input);
            input.select();
            const text = [input.dataset.warning, input.dataset.unsaved].filter(Boolean).join(' ');
            note.hidden = !text;
            note.textContent = text;
            input.parentElement.appendChild(pop);
            paint(input);
            place();
        });

        root.addEventListener('focusout', function (e) {
            const input = e.target;
            if (!isField(input)) { return; }
            if (pop.parentElement) { pop.parentElement.removeChild(pop); }
            commit(input);
        });

        // Keyboards without a minus key in keydown (some phones) still put it in the value.
        root.addEventListener('input', function (e) {
            const input = e.target;
            if (!isField(input)) { return; }
            // The value Blazor found invalid is being corrected; it checks again when the field is left.
            input.classList.remove('is-invalid');
            if (input.value.indexOf('-') >= 0) {
                input.value = input.value.replace(/-/g, '');
                setGood(input, input.dataset.good === 'false');
                return;
            }
            if (input.value.trim() === '') { input.dataset.good = 'true'; }
            paint(input);
        });

        root.addEventListener('keydown', function (e) {
            const input = e.target;
            if (!isField(input)) { return; }
            if (e.key === '-' || e.key === 'Subtract') {
                e.preventDefault();
                setGood(input, input.value.trim() === '' ? false : input.dataset.good === 'false');
                return;
            }
            if (e.key !== 'Enter' && e.key !== 'ArrowDown' && e.key !== 'ArrowUp') { return; }
            const all = fields();
            const index = all.indexOf(input);
            if (e.key === 'Enter') {
                move(e, input, all[index + (e.shiftKey ? -1 : 1)]);
                return;
            }
            const sameSlot = all.filter(function (f) { return f.dataset.slot === input.dataset.slot; });
            const at = sameSlot.indexOf(input);
            move(e, input, sameSlot[at + (e.key === 'ArrowDown' ? 1 : -1)]);
        });

        // The switch keeps focus in the field, so leaving the field still saves it.
        pop.addEventListener('mousedown', function (e) { e.preventDefault(); });
        pop.addEventListener('click', function (e) {
            const button = e.target.closest('[data-good]');
            const input = pop.parentElement && pop.parentElement.querySelector('.attempt-input');
            if (!button || !input) { return; }
            setGood(input, button.dataset.good === 'true');
        });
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
