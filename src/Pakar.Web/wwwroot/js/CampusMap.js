// Blazor prepares zone markers. Leaflet owns map rendering and interactions.
window.campusMap = (() => {
    let map, zonesLayer, spotsLayer, reference, resizeObserver, selected;
    let zones = [];

    function zoneBounds(coordinates) {
        const bounds = L.latLngBounds(coordinates);
        const southWest = bounds.getSouthWest();
        const northEast = bounds.getNorthEast();
        return [
            [southWest.lat - .00006, southWest.lng - .000035],
            [northEast.lat + .00006, northEast.lng + .000035]
        ];
    }

    function createMap(element, bounds, options = {}) {
        if (!window.L) throw new Error('Map library unavailable');
        const campus = L.latLngBounds(bounds);
        const instance = L.map(element, {
            zoomControl: false,
            minZoom: 16,
            maxZoom: 19,
            maxBounds: campus,
            maxBoundsViscosity: 1,
            bounceAtZoomLimits: false,
            zoomSnap: .25,
            ...options
        }).setView(campus.getCenter(), 17);
        L.control.zoom({ position: 'bottomright' }).addTo(instance);
        L.tileLayer('https://tile.openstreetmap.org/{z}/{x}/{y}.png', {
            maxZoom: 19,
            attribution: '&copy; <a href="https://www.openstreetmap.org/copyright">OpenStreetMap</a>'
        }).addTo(instance);
        return instance;
    }

    function init(id, dotnet, bounds) {
        dispose();
        reference = dotnet;
        map = createMap(id, bounds);
        zonesLayer = L.layerGroup().addTo(map);
        spotsLayer = L.layerGroup().addTo(map);
        resizeObserver = new ResizeObserver(() => {
            if (!map) return;
            map.invalidateSize({ pan: false });
            if (selected) focusZone(selected);
            else fit();
        });
        resizeObserver.observe(map.getContainer());
        map.on('zoomend', drawSpots);
        map.on('moveend', placeZoneLabels);
    }

    function zoneLabel(zone) {
        const label = document.createElement('span');
        const count = document.createElement('strong');
        const description = document.createElement('span');
        const name = document.createElement('small');
        count.textContent = zone.count;
        description.textContent = zone.description;
        name.textContent = zone.label;
        label.title = zone.title;
        label.append(count, description, name);
        label.style.setProperty('--badge-color', zone.color);
        return label;
    }

    function renderZones(next, selectedId) {
        if (!map) return;
        const first = zones.length === 0;
        zones = next;
        selected = selectedId;
        zonesLayer.clearLayers();

        for (const zone of zones) {
            const { coordinates, color } = zone;
            if (coordinates.length === 0) continue;
            const isSelected = zone.id === selected;
            const options = {
                color: isSelected ? '#1d9ad6' : color,
                weight: isSelected ? 4 : 2,
                fillColor: color,
                fillOpacity: zone.stale ? .1 : isSelected ? .3 : .22,
                dashArray: zone.stale ? '4 4' : undefined
            };
            const shape = zone.isPolygon
                ? L.polygon(coordinates, options)
                : L.rectangle(zoneBounds(coordinates), options);
            shape.bindTooltip(zoneLabel(zone), {
                permanent: true, direction: 'center', className: 'zone-badge', interactive: true, opacity: 1
            });
            const select = () => reference?.invokeMethodAsync('SelectFromMap', zone.id);
            shape.on('click', select);
            shape.getTooltip().on('click', select);
            shape.addTo(zonesLayer);
        }

        drawSpots();
        if (first) fit();
        placeZoneLabels();
    }

    // At low zoom, place neighboring labels around their rectangles to keep each zone tappable.
    function placeZoneLabels() {
        if (!map || !zonesLayer) return;
        const placed = [];
        const size = map.getSize();
        const gap = 5;

        for (const layer of zonesLayer.getLayers()) {
            const tooltip = layer.getTooltip();
            const element = tooltip?.getElement();
            if (!element) continue;

            const center = map.latLngToContainerPoint(tooltip.getLatLng());
            const { offsetWidth: width, offsetHeight: height } = element;
            const horizontal = width + gap;
            const vertical = height + gap;
            const offsets = [[0, 0], [0, -vertical], [0, vertical], [-horizontal, 0], [horizontal, 0],
                [-horizontal, -vertical], [horizontal, -vertical], [-horizontal, vertical], [horizontal, vertical]];
            const candidates = offsets.map(offset => {
                const left = center.x + offset[0] - width / 2;
                const top = center.y + offset[1] - height / 2;
                return { offset, left, top, right: left + width, bottom: top + height };
            });
            const visible = center.x >= 0 && center.x <= size.x && center.y >= 0 && center.y <= size.y;
            const choice = (visible && candidates.find(box =>
                box.left >= gap && box.top >= gap && box.right <= size.x - gap && box.bottom <= size.y - gap &&
                placed.every(other => box.right + gap <= other.left || other.right + gap <= box.left ||
                    box.bottom + gap <= other.top || other.bottom + gap <= box.top))) || candidates[0];

            tooltip.options.offset = L.point(choice.offset);
            tooltip.update();
            if (visible) placed.push(choice);
        }
    }

    function drawSpots() {
        if (!spotsLayer) return;
        spotsLayer.clearLayers();
        for (const zone of zones) {
            if (zone.id !== selected && map.getZoom() < 19) continue;

            for (const spot of zone.spots) {
                const label = document.createElement('span');
                label.textContent = spot.label;
                L.circleMarker(spot.location, {
                    radius: 5, weight: 2, color: '#fff', fillColor: spot.color, fillOpacity: 1
                }).bindTooltip(label).addTo(spotsLayer);
            }
        }
    }

    function fit() {
        const coordinates = zones.flatMap(zone => zone.coordinates);
        if (!map || !coordinates.length) return;
        const padding = map.getSize().x < 600 ? [45, 28] : [65, 45];
        map.fitBounds(coordinates, { padding, maxZoom: 18, animate: false });
    }

    function focusZone(id) {
        const zone = zones.find(candidate => candidate.id === id);
        if (!zone) return;
        const coordinates = zone.coordinates;
        if (coordinates.length) map.fitBounds(coordinates, { padding: [40, 40], maxZoom: 19, animate: false });
    }

    function dispose() {
        resizeObserver?.disconnect();
        map?.remove();
        map = zonesLayer = spotsLayer = reference = null;
        zones = [];
        selected = null;
    }

    return { createMap, init, renderZones, fit, focusZone, dispose };
})();
