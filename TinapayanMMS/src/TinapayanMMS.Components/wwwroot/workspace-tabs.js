// The window's tabs' keys, from anywhere, a field included: Ctrl+Tab and Ctrl+Shift+Tab go to the next one and the one before, and
// Ctrl+W closes the one showing. Under a dialog, the Menu or what the Vim keys lay over the page (the cheat sheet, the command line)
// they do nothing. On the window, so before the Vim keys. Returns an object whose dispose() stops them.
export function watchTabKeys(dotNet) {
    const stopping = new AbortController();
    const pause = ms => new Promise(done => setTimeout(done, ms));
    const dialog = () => document.querySelector(".e-dialog.e-popup-open");
    const covering = () => dialog() ?? document.querySelector(".main-menu, .vim-layer:not(.vim-flash)");
    const hasCursor = () => (document.activeElement ?? document.body) !== document.body;

    // Each press waits for the one before it to have got where it goes: the next is from there.
    let last = Promise.resolve();
    let waiting = 0;

    const press = async (method, ...args) => {
        if (stopping.signal.aborted || covering()) {
            return;
        }

        // The field with the cursor is left first, as a click on a tab leaves it, so what's half typed is kept: a picker tells the
        // app what was typed into it only a moment after (as app.js's Ctrl+S).
        const restore = hasCursor() ? window.tinapayanVim.holdCursor() : null;
        if (restore) {
            document.activeElement.blur();
            await pause(100);
        }

        // Leaving the field may have asked something: the key is dropped, and the cursor is the question's.
        const isDone = !stopping.signal.aborted && !covering() && await dotNet.invokeMethodAsync(method, ...args);
        if (isDone || !restore) {
            return;
        }

        // The same tab still shows (the only one, or Cancel): the cursor goes back, once the question answered has let go of it.
        for (let i = 0; i < 20 && (dialog() || document.activeElement?.closest(".e-dialog")); i++) {
            await pause(50);
        }
        const putBack = () => {
            if (!covering() && !hasCursor()) {
                restore();
            }
        };
        putBack();

        // A question answered takes the cursor from whatever has it as it fades out, twice (Syncfusion's dialog, some 400 ms after the
        // answer): put back each time, unless the user has clicked somewhere meanwhile.
        const watching = new AbortController();
        const options = { capture: true, signal: watching.signal };
        window.addEventListener("pointerdown", () => watching.abort(), options);
        window.addEventListener("focusout", () => setTimeout(() => {
            if (!watching.signal.aborted) {
                putBack();
            }
        }), options);
        setTimeout(() => watching.abort(), 1000);
    };

    window.addEventListener("keydown", e => {
        const closes = e.key?.toLowerCase() === "w" && !e.shiftKey;
        if (!e.ctrlKey || e.altKey || e.metaKey || !(closes || e.key === "Tab")) {
            // Until a press is done, what's typed has no field to go to, and the Vim keys would take it for commands.
            if (waiting > 0 && !e.ctrlKey && !e.altKey && !e.metaKey && !hasCursor() && !covering()) {
                e.preventDefault();
                e.stopImmediatePropagation();
            }
            return;
        }

        e.preventDefault();
        e.stopPropagation();
        if (covering() || (e.repeat && (closes || waiting > 0))) {
            return;
        }

        waiting++;
        last = last.then(() => closes ? press("CloseFromKeyAsync") : press("StepFromKeyAsync", e.shiftKey ? -1 : 1))
            .catch(error => console.error("The tabs weren't told.", error))
            .finally(() => { waiting--; });
    }, { capture: true, signal: stopping.signal });
    return { dispose: () => stopping.abort() };
}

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
