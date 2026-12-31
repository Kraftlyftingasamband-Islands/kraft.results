// Prints one set of sheets and nothing else. The rules reach the layout outside the component, so they are global. They
// are added just before printing and stay until the window says printing is over or the sheets leave the page: printing
// does not always finish when window.print() returns. A document holds one set of rules at a time.
let printed = null;

function clear() {
    if (!printed) {
        return;
    }

    window.removeEventListener("afterprint", clear);
    printed.sheets.removeAttribute("data-printing");
    printed.style.remove();
    printed = null;
}

// Everything that is neither a sheet nor around one leaves the layout. What is around the sheets keeps no space or size
// of its own, so the first sheet starts at the page's margin and no empty page follows the last.
function rules(orientation, margin) {
    return `@media print {
        @page { size: A4 ${orientation}; margin: ${margin}mm; }
        *:not(:has([data-printing]), [data-printing], [data-printing] *) { display: none !important; }
        :has([data-printing])::before, :has([data-printing])::after { content: none !important; }
        :has([data-printing]), [data-printing] {
            display: block !important;
        }
        :has([data-printing]) {
            position: static !important;
            width: auto !important;
            max-width: none !important;
            height: auto !important;
            min-height: 0 !important;
            margin: 0 !important;
            padding: 0 !important;
            border: none !important;
            background: none !important;
            overflow: visible !important;
            container-type: normal !important;
        }
    }`;
}

export function attach(sheets) {
    let button = null;
    let press = null;

    function print(orientation, margin) {
        clear();

        const style = document.createElement("style");
        style.dataset.printSheets = "";
        style.textContent = rules(orientation, margin);
        document.head.appendChild(style);
        sheets.setAttribute("data-printing", "");
        printed = { sheets, style };
        window.addEventListener("afterprint", clear);

        window.print();
    }

    // A press of the button prints here in the browser, so it works while the server cannot be reached.
    function listen(next, orientation, margin) {
        button?.removeEventListener("click", press);
        button = next;
        press = () => print(orientation, margin);
        button?.addEventListener("click", press);
    }

    return {
        print,
        listen,
        dispose() {
            listen(null);

            if (printed?.sheets === sheets) {
                clear();
            }
        },
    };
}
