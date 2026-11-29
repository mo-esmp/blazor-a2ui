// Focus helpers for the Modal component. They receive only elements the component rendered, never a value from a
// message, and they only move focus.

// Elements that can take focus with Tab; tabIndex below filters out the ones taken out of the order.
const tabbableSelector = 'a[href], area[href], button, input:not([type="hidden"]), select, textarea, iframe, summary, [contenteditable=""], [contenteditable="true"], [tabindex]';

// The elements inside the container that Tab stops at, in document order: enabled, in the tab order, rendered, not
// inert, and not a modal's focus guard.
function tabbables(container) {
    return Array.from(container.querySelectorAll(tabbableSelector)).filter(element =>
        element.tabIndex >= 0
        && !element.disabled
        && !element.classList.contains('a2ui-focus-guard')
        && !element.closest('[inert]')
        && element.getClientRects().length > 0);
}

// Focuses the element at the index (0 for the first, -1 for the last) of the container's tab stops. Returns false when
// the container has none or the element did not take focus, so the caller can fall back.
function focusAt(container, index) {
    const target = tabbables(container).at(index);
    if (!target) {
        return false;
    }

    target.focus();
    return document.activeElement === target;
}

// Focuses the container's first tab stop.
export function focusFirst(container) {
    return focusAt(container, 0);
}

// Focuses the container's last tab stop.
export function focusLast(container) {
    return focusAt(container, -1);
}
