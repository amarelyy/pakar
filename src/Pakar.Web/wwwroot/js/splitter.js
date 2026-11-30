// Drag bars of the parking map panel: one sets the panel width, one the height of the search form.
// The sizes are CSS variables on the page root and are remembered in this browser. Events are delegated from the
// document, so bars rendered later by Blazor work without being registered.
(() => {
    const bars = {
        width: { variable: '--panel-width', key: 'pakar.panelWidth', keys: ['ArrowLeft', 'ArrowRight'] },
        height: { variable: '--search-height', key: 'pakar.searchHeight', keys: ['ArrowUp', 'ArrowDown'] }
    };
    const root = document.documentElement;
    const step = 20;
    let drag = null;

    function limits(bar) {
        if (bar.dataset.split === 'width') {
            const workspace = bar.closest('.parking-workspace').clientWidth;
            // The map keeps at least a third of the row.
            return [300, Math.max(300, Math.round(workspace * 2 / 3))];
        }

        // The zone list keeps room for its heading and a part of a card.
        const view = bar.parentElement.clientHeight;
        return [0, Math.max(0, view - 220)];
    }

    function current(bar) {
        const measured = bar.dataset.split === 'width'
            ? bar.closest('.parking-panel')
            : bar.previousElementSibling;
        return measured.getBoundingClientRect()[bar.dataset.split];
    }

    function apply(bar, size) {
        const [low, high] = limits(bar);
        const value = Math.round(Math.min(high, Math.max(low, size)));
        const setting = bars[bar.dataset.split];
        root.style.setProperty(setting.variable, value + 'px');
        bar.setAttribute('aria-valuenow', value);
        try { localStorage.setItem(setting.key, value); } catch { /* Storage can be unavailable. */ }
    }

    function reset(bar) {
        const setting = bars[bar.dataset.split];
        root.style.removeProperty(setting.variable);
        bar.removeAttribute('aria-valuenow');
        try { localStorage.removeItem(setting.key); } catch { /* Storage can be unavailable. */ }
    }

    for (const setting of Object.values(bars)) {
        try {
            const saved = Number(localStorage.getItem(setting.key) ?? NaN);
            if (Number.isFinite(saved))
                root.style.setProperty(setting.variable, saved + 'px');
        } catch { /* Storage can be unavailable. */ }
    }

    document.addEventListener('pointerdown', event => {
        const bar = event.target.closest?.('[data-split]');
        if (!bar || event.button !== 0) return;

        event.preventDefault();
        bar.setPointerCapture(event.pointerId);
        const horizontal = bar.dataset.split === 'width';
        drag = { bar, horizontal, start: horizontal ? event.clientX : event.clientY, size: current(bar) };
        bar.classList.add('dragging');
        document.body.style.userSelect = 'none';
    });

    document.addEventListener('pointermove', event => {
        if (drag)
            apply(drag.bar, drag.size + (drag.horizontal ? event.clientX : event.clientY) - drag.start);
    });

    function stop() {
        if (!drag) return;
        drag.bar.classList.remove('dragging');
        document.body.style.userSelect = '';
        drag = null;
    }

    document.addEventListener('pointerup', stop);
    document.addEventListener('pointercancel', stop);

    // A double click goes back to the normal size.
    document.addEventListener('dblclick', event => {
        const bar = event.target.closest?.('[data-split]');
        if (bar) reset(bar);
    });

    document.addEventListener('keydown', event => {
        const bar = event.target.closest?.('[data-split]');
        if (!bar) return;

        const direction = bars[bar.dataset.split].keys.indexOf(event.key);
        if (direction >= 0) {
            event.preventDefault();
            apply(bar, current(bar) + (direction === 0 ? -step : step));
        } else if (event.key === 'Home') {
            event.preventDefault();
            reset(bar);
        }
    });
})();
