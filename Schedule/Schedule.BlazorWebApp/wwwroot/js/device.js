// Small helpers about the person's screen/device.

// True on narrow screens (phones), so pages can start in their phone-friendly view.
export function isNarrow(maxWidthPx) {
    return window.matchMedia(`(max-width: ${maxWidthPx}px)`).matches;
}
