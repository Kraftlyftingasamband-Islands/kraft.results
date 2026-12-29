// Scrolls the bar sideways so the current page's link is in view, centred when the bar is too narrow for all links.
// It sets the bar's own scrollLeft, not scrollIntoView, so the page itself does not move up or down.
export function scrollToCurrent(bar) {
    if (!bar || bar.scrollWidth <= bar.clientWidth) {
        return;
    }

    const current = bar.querySelector("[aria-current='page']");
    if (!current) {
        return;
    }

    const barBox = bar.getBoundingClientRect();
    const linkBox = current.getBoundingClientRect();
    const offset = linkBox.left - barBox.left + bar.scrollLeft;
    bar.scrollLeft = Math.max(0, offset - (bar.clientWidth - linkBox.width) / 2);
}
