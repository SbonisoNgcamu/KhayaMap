(() => {
    'use strict';
    const configurationElement = document.getElementById('property-configuration');
    if (!configurationElement) return;
    const configuration = JSON.parse(configurationElement.textContent);
    const dialog = document.getElementById('gallery-dialog');
    const image = document.getElementById('gallery-image');
    const galleryError = document.getElementById('gallery-image-error');
    let currentIndex = 0, lastTrigger;

    document.querySelectorAll('[data-listing-image]').forEach(photo => {
        const showFallback = () => {
            if (photo.dataset.fallback) return;
            photo.dataset.fallback = 'true';
            photo.src = '/images/listing-illustration.svg';
            photo.alt = 'Photo unavailable; this is a house illustration, not a property photograph';
            const note = document.createElement('span');
            note.className = 'image-caption';
            note.textContent = 'Photo unavailable · illustration';
            photo.parentElement.append(note);
        };
        photo.addEventListener('error', showFallback);
        // A missing image can fail before this deferred script executes.
        if (photo.complete && photo.naturalWidth === 0) showFallback();
    });

    function showImage(index) {
        if (index < 0 || index >= configuration.gallery.length) return;
        currentIndex = index;
        const selected = configuration.gallery[index];
        galleryError.hidden = true;
        image.hidden = false;
        image.alt = selected.altText || 'Property image';
        image.src = selected.url;
        document.getElementById('gallery-count').textContent = `${index + 1} / ${configuration.gallery.length}`;
        document.getElementById('gallery-caption').textContent = selected.altText || 'Property image';
        document.getElementById('previous-image').disabled = index === 0;
        document.getElementById('next-image').disabled = index === configuration.gallery.length - 1;
    }
    document.querySelectorAll('[data-gallery-index]').forEach(button => button.addEventListener('click', () => {
        const index = Number(button.dataset.galleryIndex);
        if (!Number.isInteger(index) || index < 0 || index >= configuration.gallery.length) return;
        lastTrigger = button;
        showImage(index);
        dialog.showModal();
    }));
    document.getElementById('close-gallery').addEventListener('click', () => dialog.close());
    document.getElementById('previous-image').addEventListener('click', () => showImage(currentIndex - 1));
    document.getElementById('next-image').addEventListener('click', () => showImage(currentIndex + 1));
    dialog.addEventListener('keydown', event => {
        if (event.key === 'ArrowLeft') { event.preventDefault(); showImage(currentIndex - 1); }
        if (event.key === 'ArrowRight') { event.preventDefault(); showImage(currentIndex + 1); }
    });
    dialog.addEventListener('close', () => lastTrigger?.focus());
    image.addEventListener('error', () => { image.hidden = true; galleryError.hidden = false; });
    image.addEventListener('load', () => { image.hidden = false; galleryError.hidden = true; });

    const mapMessage = document.getElementById('property-map-message');
    if (!window.L) { mapMessage.textContent = 'The map could not load. The locality is shown above; the exact address remains private.'; return; }
    const settings = configuration.map;
    const position = [configuration.latitude, configuration.longitude];
    const map = L.map('property-map', { scrollWheelZoom: false, minZoom: 4, maxZoom: settings.maxZoom }).setView(position, 13);
    const attribution = document.createElement('a');
    attribution.href = settings.attributionUrl;
    attribution.textContent = settings.attributionText;
    attribution.target = '_blank';
    attribution.rel = 'noopener';
    const tiles = L.tileLayer(settings.tileUrl, { attribution: '© ' + attribution.outerHTML,
        maxZoom: settings.maxZoom, noWrap: true, keepBuffer: 1, updateWhenIdle: true, detectRetina: false }).addTo(map);
    tiles.on('tileerror', () => { mapMessage.textContent = 'Map tiles are unavailable. The locality is still shown above.'; });
    tiles.on('tileload', () => { mapMessage.textContent = ''; });
    L.circleMarker(position, { radius: 36, color: '#007f70', weight: 1, opacity: 0.25, fillColor: '#007f70', fillOpacity: 0.12, interactive: false }).addTo(map);
    L.circleMarker(position, { radius: 9, color: 'white', weight: 3, fillColor: '#007f70', fillOpacity: 1 })
        .bindTooltip('Approximate public area · not an exact address').addTo(map);
})();
