// The window's tabs (Layout/WorkspaceTabs.razor), when there are more than fit: the wheel over them scrolls them sideways, as they
// show no scroll bar. The listener goes with the strip.
export function scrollByWheel(strip) {
    strip.addEventListener("wheel", e => {
        if (e.deltaY !== 0 && strip.scrollWidth > strip.clientWidth) {
            strip.scrollLeft += e.deltaY;
            e.preventDefault();
        }
    }, { passive: false });
}
