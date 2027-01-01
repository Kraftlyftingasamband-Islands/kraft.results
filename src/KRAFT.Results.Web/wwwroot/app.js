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
    // Centred, so the sticky bar at the top of the results page does not cover the field.
    focusField: function (id) {
        const el = document.getElementById(id);
        if (!el) { return; }
        el.focus({ preventScroll: true });
        el.scrollIntoView({ block: 'center' });
    },
    // The results page: the cursor goes to the lifter's first empty field, in page order, or to the first field
    // when none is empty. A typed place is the lifter's first field. The lifter is remembered as reached from the search, so Enter in their last field returns there.
    focusAttempt: function (participationId) {
        const own = Array.from(document.querySelectorAll('#place-' + participationId + ', .attempt-input[id^="attempt-' + participationId + '-"]'));
        if (own.length === 0) { return; }
        const target = own.find(function (f) { return f.value.trim() === ''; }) || own[0];
        window.Kraftresults.focusField(target.id);
        const root = target.closest('.entry-results');
        if (root) { root._fromSearch = participationId; }
    },
    // Back to "Keppandi"; on a phone the folded add form is opened, which focuses the search itself.
    returnToSearch: function () {
        const toggle = document.querySelector('.add-toggle');
        if (toggle && toggle.getAttribute('aria-expanded') === 'false' && toggle.offsetParent !== null) {
            toggle.click();
            return;
        }
        const search = document.getElementById('athlete-input');
        if (search) { search.focus(); }
    },
    // "Keppandi" when it shows; on a phone with the add form folded, the button that opens it.
    focusSearch: function () {
        const search = document.getElementById('athlete-input');
        if (search && search.offsetParent !== null) {
            search.focus();
            return;
        }
        const toggle = document.querySelector('.add-toggle');
        if (toggle) { toggle.focus(); }
    },
    focusElement: function (id) {
        const el = document.getElementById(id);
        if (el) { el.focus(); }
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

        const fieldSelector = '.attempt-input, .place-input';
        const isField = function (el) { return el && el.matches && el.matches(fieldSelector); };
        // A typed place moves and saves like an attempt, but has no Gilt/Ógilt mark.
        const isPlace = function (input) { return input.classList.contains('place-input'); };
        const fields = function () { return Array.from(root.querySelectorAll(fieldSelector)); };
        const state = function (input) { return input.value + '|' + input.dataset.good; };
        const lifterOf = function (input) {
            const match = /^(?:attempt|place)-(\d+)/.exec(input.id);
            return match ? Number(match[1]) : null;
        };
        // Puts back the value and mark the field held when it got focus or was last saved.
        const restore = function (input) {
            const saved = input._committed;
            if (saved === undefined) { return; }
            const bar = saved.lastIndexOf('|');
            const good = saved.slice(bar + 1);
            input.value = saved.slice(0, bar);
            if (good === 'undefined') { delete input.dataset.good; } else { input.dataset.good = good; }
            paint(input);
        };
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

        // Writes a place as PlaceSlot.Type does: trimmed, a whole number without leading zeros.
        const formatPlace = function (text) {
            const trimmed = text.trim();
            const match = /^0*([1-9]\d*)$/.exec(trimmed);
            return match ? match[1] : trimmed;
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
        const judging = pop.querySelector('.attempt-switch');

        const paint = function (input) {
            const empty = input.value.trim() === '';
            const good = input.dataset.good !== 'false';
            input.classList.toggle('is-empty', empty);
            if (isPlace(input)) { return; }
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
            if (isPlace(input)) {
                input.value = formatPlace(input.value);
                paint(input);
            } else {
                const formatted = formatWeight(input.value);
                if (formatted !== null) { input.value = formatted; }
                // A minus on a field left empty saves nothing, so a number typed on a later visit starts good.
                if (input.value.trim() === '') { setGood(input, true); }
            }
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
            if (root._fromSearch !== undefined && lifterOf(input) !== root._fromSearch) { root._fromSearch = undefined; }
            input._committed = state(input);
            input.select();
            const text = [input.dataset.warning, input.dataset.unsaved].filter(Boolean).join(' ');
            note.hidden = !text;
            note.textContent = text;
            paint(input);
            judging.hidden = isPlace(input);
            if (judging.hidden && note.hidden) { return; }
            input.parentElement.appendChild(pop);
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
            if (isPlace(input)) {
                paint(input);
                return;
            }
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
            if (!isPlace(input) && (e.key === '-' || e.key === 'Subtract')) {
                e.preventDefault();
                setGood(input, input.value.trim() === '' ? false : input.dataset.good === 'false');
                return;
            }
            // Handled, so the menus' own Escape listeners pass it by.
            if (e.key === 'Escape') {
                e.preventDefault();
                restore(input);
                root._fromSearch = undefined;
                window.Kraftresults.returnToSearch();
                return;
            }
            if (e.key !== 'Enter' && e.key !== 'ArrowDown' && e.key !== 'ArrowUp') { return; }
            const all = fields();
            const index = all.indexOf(input);
            const lifter = lifterOf(input);
            const own = all.filter(function (f) { return lifterOf(f) === lifter; });
            if (e.key === 'Enter' && !e.shiftKey && lifter === root._fromSearch && own[own.length - 1] === input) {
                e.preventDefault();
                commit(input);
                root._fromSearch = undefined;
                window.Kraftresults.returnToSearch();
                return;
            }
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
        // default prevented keeps a type="search" input from clearing its text, keeps an enclosing
        // dialog open and tells the document-level Escape listeners of the enclosing menu or drawer
        // to ignore it. Enter then picks an option instead of submitting an enclosing form.
        el.addEventListener('keydown', function (e) {
            const isOpen = el.getAttribute('aria-expanded') === 'true';
            if (e.key === 'ArrowDown' || e.key === 'ArrowUp' || ((e.key === 'Escape' || e.key === 'Enter') && isOpen)) {
                e.preventDefault();
            }
        });
    },
    // Enter in a dialog's class fields and in "Kennitala" submits its form, which browsers do not do from a select,
    // nor from a text field while the submit button is disabled. The listener is on the dialog, since its fields may
    // be drawn later. No button is passed to requestSubmit: the server may not have enabled it yet.
    setupEnterSubmit: function (id) {
        const dialog = document.getElementById(id);
        if (!dialog) { return; }
        const isListOpen = function (select) {
            // Browsers without :open throw on the selector.
            try { return select.matches(':open'); } catch { return false; }
        };
        dialog.addEventListener('keydown', function (e) {
            const field = e.target;
            if (e.key !== 'Enter' || !field.form) { return; }
            if (field instanceof HTMLSelectElement) {
                const lacksChoice = Array.from(field.form.querySelectorAll('select')).some(function (s) { return s.value === ''; });
                if (lacksChoice || isListOpen(field)) { return; }
            } else if (!field.matches('input[id$="-kennitala"]')) {
                return;
            }
            e.preventDefault();
            if (!e.repeat) { field.form.requestSubmit(); }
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
