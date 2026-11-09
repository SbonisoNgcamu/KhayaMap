(() => {
    'use strict';
    const steps = document.querySelector('.wizard-steps');
    const activeStep = steps?.querySelector('.current');
    if (activeStep) steps.scrollLeft += activeStep.getBoundingClientRect().left - steps.getBoundingClientRect().left - (steps.clientWidth - activeStep.offsetWidth) / 2;
    const host = document.getElementById('landlord-location-map');
    if (host && window.L) {
        const latitude = document.getElementById('Location_Latitude');
        const longitude = document.getElementById('Location_Longitude');
        const settings = JSON.parse(document.getElementById('landlord-map-settings').textContent);
        const point = () => [Number(latitude.value), Number(longitude.value)];
        const map = L.map(host, { scrollWheelZoom: false }).setView(point(), 14);
        const tiles = L.tileLayer(settings.tileUrl, { maxZoom: settings.maxZoom, attribution: `<a href="${settings.attributionUrl}">${settings.attributionText}</a>` }).addTo(map);
        const marker = L.marker(point(), { draggable: true, title: 'Private property location', alt: 'Drag private property pin' }).addTo(map);
        const rounded = x => Math.sign(x) * Math.round(Math.abs(x) * 100) / 100;
        const publicArea = L.circle(point().map(rounded), { radius: 800, color: '#007f70', fillOpacity: .14 }).addTo(map);
        const updateArea = () => publicArea.setLatLng(point().map(rounded));
        marker.on('dragend', () => { const position = marker.getLatLng(); latitude.value = position.lat.toFixed(6); longitude.value = position.lng.toFixed(6); updateArea(); });
        [latitude, longitude].forEach(input => input.addEventListener('change', () => {
            const [lat, lng] = point();
            if (lat < -35 || lat > -22 || lng < 16 || lng > 33 || !Number.isFinite(lat + lng)) return;
            marker.setLatLng(point()); map.panTo(point()); updateArea();
        }));
        tiles.on('tileerror', () => { document.getElementById('location-map-message').textContent = 'Map tiles could not load. You can still enter the private coordinates below.'; });
    }
    const picker = document.getElementById('listing-photos');
    if (picker) {
        let urls = [];
        const clear = () => { urls.forEach(url => URL.revokeObjectURL(url)); urls = []; };
        picker.addEventListener('change', () => {
            clear(); const previews = document.getElementById('photo-previews'); previews.replaceChildren();
            const files = Array.from(picker.files);
            const valid = files.length <= 5 && files.every(file => file.size > 0 && file.size <= 6 * 1024 * 1024 && ['image/jpeg', 'image/png', 'image/webp'].includes(file.type));
            picker.setCustomValidity(valid ? '' : 'Choose up to five JPEG, PNG or WebP photos, each up to 6 MiB.');
            if (!valid) { picker.reportValidity(); return; }
            files.forEach(file => { const url = URL.createObjectURL(file); urls.push(url); const image = new Image(); image.src = url; image.alt = `Selected photo preview: ${file.name}`; previews.append(image); });
        });
        window.addEventListener('pagehide', clear);
    }
})();
