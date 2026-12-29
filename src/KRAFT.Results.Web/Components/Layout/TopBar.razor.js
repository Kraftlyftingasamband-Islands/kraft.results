export function initialize(dotNetRef) {
    const onKeyDown = (e) => {
        if (e.key === 'Escape' && !e.defaultPrevented) {
            dotNetRef.invokeMethodAsync('CloseFromJs');
            focusTrigger();
        }
    };

    const onSlash = (e) => {
        if (!isSearchShortcut(e)) {
            return;
        }

        const box = searchBoxForShortcut();
        if (box) {
            e.preventDefault();
            box.focus();
        }
    };

    const onClick = (e) => {
        const wrapper = document.getElementById('user-dropdown-wrapper');
        const dropdownMenu = document.getElementById('user-dropdown');
        if (wrapper && dropdownMenu && !wrapper.contains(e.target)) {
            dotNetRef.invokeMethodAsync('CloseFromJs');
            focusTrigger();
        }
    };

    document.addEventListener('keydown', onKeyDown);
    document.addEventListener('keydown', onSlash);
    document.addEventListener('click', onClick, true);

    return {
        dispose: () => {
            document.removeEventListener('keydown', onKeyDown);
            document.removeEventListener('keydown', onSlash);
            document.removeEventListener('click', onClick, true);
        }
    };
}

export function focusFirstDropdownItem() {
    const item = document.querySelector('#user-dropdown a, #user-dropdown button');
    item?.focus();
}

function focusTrigger() {
    const trigger = document.querySelector('.user-button');
    trigger?.focus();
}

// e.key is the typed character, so "/" is matched on layouts where it is Shift+7.
function isSearchShortcut(e) {
    if (e.key !== '/' || e.ctrlKey || e.altKey || e.metaKey || e.defaultPrevented) {
        return false;
    }

    const target = e.target;
    if (target instanceof Element && (target.closest('input, textarea, select') || target.isContentEditable)) {
        return false;
    }

    // The operator screen reads Space, G and O from the document; a focused search box would swallow them.
    return !isDialogOpen() && !document.querySelector('.op-root');
}

function isDialogOpen() {
    if (document.querySelector('dialog[open]')) {
        return true;
    }

    return Array.from(document.querySelectorAll('[aria-modal="true"]')).some(isRendered);
}

// The phone menu comes first in the document and stays rendered while closed (max-height: 0),
// so the boxes are tried in order of where the cursor belongs.
function searchBoxForShortcut() {
    const topBarBox = document.querySelector('.top-bar-search .global-search-input');
    if (topBarBox && isRendered(topBarBox)) {
        return topBarBox;
    }

    const menuBox = document.querySelector('#main-nav.is-open .global-search-input');
    if (menuBox) {
        return menuBox;
    }

    return document.querySelector('main .global-search-input');
}

function isRendered(el) {
    return el.getClientRects().length > 0;
}
