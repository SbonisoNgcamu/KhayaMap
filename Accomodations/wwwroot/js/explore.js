/* KhayaMap discovery. Leaflet 1.9.4 + markercluster 1.5.3, served locally. */
(() => {
    'use strict';
    const app = document.getElementById('explore-app');
    if (!app) return;
    const form = document.getElementById('search-form');
    const list = document.getElementById('results-list');
    const message = document.getElementById('search-message');
    const preview = document.getElementById('selection-preview');
    const configuration = JSON.parse(document.getElementById('map-configuration').textContent);
    const settings = configuration.map;
    const urlState = new URLSearchParams(location.search);
    const mediaMobile = matchMedia('(max-width:767px)');
    let page = 1, requestNumber = 0, abortController, debounceTimer, selectedId;
    let markers = new Map(), latestResult, lastLocation = '', lastProvince = '';
    let focusedId = urlState.get('focus');
    const currency = value => 'R' + new Intl.NumberFormat('en-ZA', {
        minimumFractionDigits: Number.isInteger(value) ? 0 : 2, maximumFractionDigits: 2
    }).format(value).replace(/[\u00a0\u202f,]/g, ' ');
    const icon = name => `<svg class="icon" aria-hidden="true"><use href="/images/icons.svg#${name}"></use></svg>`;
    const escapeHtml = value => String(value ?? '').replace(/[&<>"']/g, character => ({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[character]));
    const setMessage = (text, error = false) => { message.textContent = text; message.classList.toggle('is-error', error); };
    const title = item => item.title.replace(/^DEMO: /, '');
    const price = item => (item.availableUnitCount > 1 ? 'From ' : '') + currency(item.monthlyRent);

    for (const control of form.elements) {
        if (!control.name || !urlState.has(control.name)) continue;
        if (control.type === 'checkbox') control.checked = urlState.get(control.name) === 'true';
        else control.value = urlState.get(control.name);
    }
    if (!window.L || !L.markerClusterGroup) {
        setMessage('The map could not start. Reload this page to try again.', true);
        list.setAttribute('aria-busy', 'false');
        return;
    }

    const map = L.map('discovery-map', {
        zoomControl: false, minZoom: 4, maxZoom: settings.maxZoom,
        maxBounds: [[-85, -180], [85, 180]], maxBoundsViscosity: 1,
        scrollWheelZoom: true
    }).setView([settings.latitude, settings.longitude], settings.zoom);
    // A display:none map has zero-size bounds. Preserve the last visible viewport for list-mode searches.
    let lastVisibleBounds = map.getBounds();
    let lastVisibleSize = map.getSize();
    const mapIsVisible = () => map.getContainer().offsetParent !== null;
    const refreshMapSize = () => { if (mapIsVisible()) map.invalidateSize({ pan: false }); };
    L.control.zoom({ position: 'topright' }).addTo(map);
    const attribution = document.createElement('a');
    attribution.href = settings.attributionUrl;
    attribution.textContent = settings.attributionText;
    attribution.target = '_blank';
    attribution.rel = 'noopener';
    const tiles = L.tileLayer(settings.tileUrl, {
        attribution: '© ' + attribution.outerHTML,
        maxZoom: settings.maxZoom, noWrap: true, keepBuffer: 1,
        updateWhenIdle: true, detectRetina: false
    }).addTo(map);
    tiles.on('tileerror', () => document.getElementById('tile-error').hidden = false);
    tiles.on('tileload', () => document.getElementById('tile-error').hidden = true);
    const cluster = L.markerClusterGroup({ maxClusterRadius: 45, showCoverageOnHover: false,
        spiderfyOnMaxZoom: true, disableClusteringAtZoom: 12, animate: !matchMedia('(prefers-reduced-motion: reduce)').matches });
    map.addLayer(cluster);

    function updateChips() {
        const activeType = form.elements.AccommodationTypeId.value;
        document.querySelectorAll('[data-type]').forEach(chip => {
            const active = chip.dataset.type === activeType;
            chip.classList.toggle('active', active);
            chip.setAttribute('aria-pressed', String(active));
        });
        const count = ['AccommodationTypeId', 'ProvinceId', 'Bedrooms', 'IsFurnished', 'MinimumRating']
            .filter(name => form.elements[name].value !== '').length + Number(form.elements.VerifiedOnly.checked);
        const badge = document.getElementById('filter-count');
        badge.textContent = count;
        badge.hidden = count === 0;
    }

    function cardMarkup(item) {
        return `<article class="listing-card ${item.propertyId === selectedId ? 'is-selected' : ''}" data-property-id="${item.propertyId}">
            <div class="listing-image"><img src="/images/listing-illustration.svg" alt="House illustration; not a property photograph" loading="lazy" width="640" height="380"><span class="image-caption">Illustration · ${item.isDemonstration ? 'demo property' : 'photo unavailable'}</span><span class="type-badge">${escapeHtml(item.accommodationType)}</span>${!item.isDemonstration ? `<a class="listing-save" href="/Properties/${item.propertyId}#unit-${item.rentalUnitId}" aria-label="Open ${escapeHtml(title(item))} to save a unit">${icon('heart')}</a>` : ''}</div>
            <div class="listing-content"><div class="listing-location">${icon('pin')}${escapeHtml(item.area)}<span class="tiny-tag">${item.isDemonstration ? 'DEMO' : 'Available'}</span></div><h3>${escapeHtml(title(item))}</h3>
            <div class="listing-facts"><span>${icon('bed')}${item.bedrooms} bed</span><span>${icon('bath')}${item.bathrooms} bath</span><span>${item.isFurnished ? 'Furnished' : 'Unfurnished'}</span></div>
            <p class="listing-costs">${item.reviewCount > 0 ? `${Number(item.averageRating).toFixed(1)} / 5 · ${item.reviewCount} approved viewing ${item.reviewCount === 1 ? 'review' : 'reviews'}` : 'No approved viewing reviews yet'}</p><div class="listing-price"><strong>${price(item)}</strong><span>/ month</span></div><p class="listing-costs">Deposit ${currency(item.depositAmount)} · additional ${currency(item.additionalMonthlyCharges)}/month${item.availableUnitCount > 1 ? '<br>Costs shown for the lowest-priced matching unit.' : ''}</p>
            <div class="listing-bottom"><span class="landlord-status">${item.isVerified ? 'Verified landlord' : 'Unverified landlord'}</span><a class="details-link" href="/Properties/${item.propertyId}">View details ${icon('arrow')}</a><button type="button" data-show-property="${item.propertyId}" aria-label="Show ${escapeHtml(title(item))} on map">Show on map</button></div></div></article>`;
    }

    function highlight(id) {
        markers.forEach((marker, propertyId) => marker.getElement()?.classList.toggle('is-active', id === propertyId));
        list.querySelectorAll('[data-property-id]').forEach(card => card.classList.toggle('is-selected', Number(card.dataset.propertyId) === id));
    }

    function selectMarker(item, marker) {
        selectedId = item.propertyId;
        highlight(selectedId);
        const card = list.querySelector(`[data-property-id="${selectedId}"]`);
        if (!mediaMobile.matches && card) card.scrollIntoView({ behavior: 'smooth', block: 'nearest' });
        if (mediaMobile.matches) {
            preview.innerHTML = `<button type="button" aria-label="Close selected listing">${icon('close')}</button><strong>${escapeHtml(title(item))}</strong><p>${escapeHtml(item.area)} · ${price(item)} / month</p><p>${item.isDemonstration ? 'Fictional demo listing · ' : ''}Approximate location.</p><a href="/Properties/${item.propertyId}">View details and rental costs →</a>`;
            preview.hidden = false;
            preview.querySelector('button').addEventListener('click', () => { preview.hidden = true; selectedId = null; highlight(null); });
        } else marker.openPopup();
    }

    function render(result) {
        latestResult = result;
        preview.hidden = true;
        list.innerHTML = result.items.length ? result.items.map(cardMarkup).join('') :
            `<div class="empty-state">${icon('home')}<h3>A little further could be the one.</h3><p>No available places match this search. Try widening the map or adjusting your budget and filters.</p><button type="button" class="button button-outline" data-reset-search>Reset search</button></div>`;
        document.getElementById('results-title').textContent = `${result.totalCount} ${result.totalCount === 1 ? 'place' : 'places'} to explore`;
        document.getElementById('results-subtitle').textContent = result.items.some(item => item.isDemonstration)
            ? 'Fictional demo listings · not real rental offers.' : 'Published, available accommodation in this map area.';
        document.getElementById('pagination').hidden = result.totalCount <= result.pageSize;
        document.getElementById('page-label').textContent = `Page ${result.page} of ${Math.max(1, Math.ceil(result.totalCount / result.pageSize))}`;
        document.getElementById('previous-page').disabled = result.page <= 1;
        document.getElementById('next-page').disabled = result.page * result.pageSize >= result.totalCount;
        cluster.clearLayers();
        markers = new Map();
        result.markers.forEach(item => {
            const label = price(item);
            const pinWidth = label.length > 8 ? 116 : 86;
            const marker = L.marker([item.latitude, item.longitude], {
                icon: L.divIcon({ className: 'price-pin', html: `<span>${label}</span>`, iconSize: [pinWidth, 36], iconAnchor: [pinWidth / 2, 18] }),
                title: `${item.title}, ${label} per month`, alt: `${item.area}, ${label} per month`, keyboard: true
            });
            const popup = document.createElement('div');
            popup.innerHTML = `<div class="popup-title">${escapeHtml(title(item))}</div><div>${escapeHtml(item.area)}</div><div class="popup-rent">${label}<small> / month</small></div><div class="popup-note">${item.availableUnitCount} matching ${item.availableUnitCount === 1 ? 'unit' : 'units'} · approximate location${item.isDemonstration ? '<br>Fictional development demonstration' : ''}</div><a href="/Properties/${item.propertyId}">View details and rental costs →</a>`;
            marker.bindPopup(popup, { autoPan: false });
            marker.on('click', () => selectMarker(item, marker));
            markers.set(item.propertyId, marker);
            cluster.addLayer(marker);
        });
        if (result.mapLimitReached) setMessage('Showing up to 200 map pins. Zoom in to explore the rest.');
        highlight(selectedId);
        if (focusedId && markers.has(Number(focusedId))) {
            const marker = markers.get(Number(focusedId));
            focusedId = null;
            cluster.zoomToShowLayer(marker, () => marker.fire('click'));
        }
    }

    async function search(resetPage = true) {
        if (!form.reportValidity()) return;
        const min = form.elements.MinRent.value, max = form.elements.MaxRent.value;
        if (min !== '' && max !== '' && Number(min) > Number(max)) {
            setMessage('Your minimum rent must be lower than or equal to your maximum rent.', true);
            return;
        }
        if (resetPage) page = 1;
        updateChips();
        const params = new URLSearchParams();
        for (const [key, value] of new FormData(form)) if (String(value).trim() !== '') params.set(key, value);
        params.set('Page', page);
        params.set('PageSize', '12');
        if (mapIsVisible()) {
            lastVisibleBounds = map.getBounds();
            lastVisibleSize = map.getSize();
        } else {
            // Area search/reset may move a hidden map. Reconstruct its viewport using the last real dimensions.
            const centre = map.project(map.getCenter(), map.getZoom());
            const halfSize = lastVisibleSize.divideBy(2);
            lastVisibleBounds = L.latLngBounds(map.unproject(centre.subtract(halfSize)), map.unproject(centre.add(halfSize)));
        }
        const bounds = lastVisibleBounds;
        params.set('South', Math.max(-90, bounds.getSouth()).toFixed(6));
        params.set('North', Math.min(90, bounds.getNorth()).toFixed(6));
        params.set('West', Math.max(-180, bounds.getWest()).toFixed(6));
        params.set('East', Math.min(180, bounds.getEast()).toFixed(6));
        const browserUrl = new URL(location.href);
        browserUrl.search = params.toString();
        history.replaceState(null, '', browserUrl);
        abortController?.abort();
        abortController = new AbortController();
        const currentRequest = ++requestNumber;
        list.setAttribute('aria-busy', 'true');
        if (!latestResult) list.innerHTML = '<div class="skeleton"></div><div class="skeleton"></div>';
        setMessage('Finding available places…');
        try {
            const response = await fetch(`${app.dataset.resultsUrl}?${params}`, { signal: abortController.signal, headers: { Accept: 'application/json' } });
            if (!response.ok) {
                const problem = await response.json().catch(() => ({}));
                throw new Error(response.status === 400 ? Object.values(problem.errors || {}).flat().join(' ') || 'Please check your search filters.' : 'We couldn’t reach the listings. Please try again.');
            }
            const result = await response.json();
            if (currentRequest !== requestNumber) return;
            setMessage('');
            render(result);
        } catch (error) {
            if (error.name === 'AbortError' || currentRequest !== requestNumber) return;
            setMessage(error.message, true);
            // Clear stale results so an old rent is never shown as a match for the new filter.
            latestResult = null;
            cluster.clearLayers();
            markers.clear();
            preview.hidden = true;
            document.getElementById('results-title').textContent = 'Let’s try that again';
            document.getElementById('pagination').hidden = true;
            list.innerHTML = `<div class="empty-state">${icon('compass')}<h3>Couldn’t load places just yet.</h3><p>Please check your connection and try again.</p><button type="button" class="button button-outline" data-retry>Try again</button></div>`;
        } finally {
            if (currentRequest === requestNumber) list.setAttribute('aria-busy', 'false');
        }
    }

    function scheduleSearch() { clearTimeout(debounceTimer); debounceTimer = setTimeout(() => search(), 350); }
    function submitSearch() {
        clearTimeout(debounceTimer);
        const locationText = form.elements.Location.value.trim();
        const province = form.elements.ProvinceId.value;
        const area = configuration.areas.find(area => area.name.toLowerCase() === locationText.toLowerCase());
        const locationChanged = locationText !== lastLocation || province !== lastProvince;
        lastLocation = locationText;
        lastProvince = province;
        if (locationChanged && area) {
            map.setView([area.latitude, area.longitude], 12, { animate: false });
        } else if (locationChanged && (locationText || province)) {
            // Text may identify a city/province not present in the bounded locality hints.
            map.fitBounds([[-35.5, 16], [-22, 33.5]], { animate: false });
        }
        clearTimeout(debounceTimer);
        search();
    }

    map.on('moveend', () => { if (mapIsVisible()) scheduleSearch(); });
    form.addEventListener('submit', event => { event.preventDefault(); submitSearch(); });
    form.addEventListener('change', event => { if (event.target.tagName === 'SELECT' || event.target.type === 'checkbox') submitSearch(); });
    document.querySelectorAll('[data-type]').forEach(button => button.addEventListener('click', () => {
        form.elements.AccommodationTypeId.value = button.dataset.type;
        submitSearch();
    }));
    const filtersToggle = document.querySelector('.filters-toggle');
    filtersToggle.addEventListener('click', () => {
        const panel = document.getElementById('extra-filters');
        panel.hidden = !panel.hidden;
        filtersToggle.setAttribute('aria-expanded', String(!panel.hidden));
        refreshMapSize();
    });
    document.addEventListener('keydown', event => {
        if (event.key === 'Escape') { document.getElementById('extra-filters').hidden = true; filtersToggle.setAttribute('aria-expanded', 'false'); preview.hidden = true; filtersToggle.focus(); }
    });
    function resetSearch() { form.reset(); selectedId = null; focusedId = null; lastLocation = ''; lastProvince = ''; map.setView([settings.latitude, settings.longitude], settings.zoom, { animate: false }); clearTimeout(debounceTimer); search(); }
    document.getElementById('clear-filters').addEventListener('click', resetSearch);
    document.getElementById('reset-map').addEventListener('click', () => { form.elements.Location.value = ''; form.elements.ProvinceId.value = ''; lastLocation = ''; lastProvince = ''; map.setView([settings.latitude, settings.longitude], settings.zoom, { animate: false }); clearTimeout(debounceTimer); search(); });
    document.getElementById('previous-page').addEventListener('click', () => { page = Math.max(1, page - 1); search(false); });
    document.getElementById('next-page').addEventListener('click', () => { if (latestResult && page * latestResult.pageSize < latestResult.totalCount) { page++; search(false); } });
    list.addEventListener('click', event => {
        if (event.target.closest('[data-retry]')) search();
        if (event.target.closest('[data-reset-search]')) resetSearch();
        const showButton = event.target.closest('[data-show-property]');
        if (!showButton) return;
        const id = Number(showButton.dataset.showProperty);
        const marker = markers.get(id);
        if (!marker) { setMessage('Zoom in to this result’s area to see its map pin.'); return; }
        app.classList.remove('show-list');
        updateMobileToggle();
        refreshMapSize();
        cluster.zoomToShowLayer(marker, () => marker.fire('click'));
    });
    list.addEventListener('mouseover', event => { const card = event.target.closest('[data-property-id]'); if (card) highlight(Number(card.dataset.propertyId)); });
    list.addEventListener('mouseleave', () => highlight(selectedId));
    list.addEventListener('focusin', event => { const card = event.target.closest('[data-property-id]'); if (card) highlight(Number(card.dataset.propertyId)); });
    function updateMobileToggle() {
        const showList = app.classList.contains('show-list');
        document.getElementById('mobile-view-toggle').innerHTML = icon(showList ? 'map' : 'list') + `<span>${showList ? 'Show map' : 'Show listings'}</span>`;
    }
    document.getElementById('mobile-view-toggle').addEventListener('click', () => {
        if (mapIsVisible()) { lastVisibleBounds = map.getBounds(); lastVisibleSize = map.getSize(); }
        app.classList.toggle('show-list');
        updateMobileToggle();
        requestAnimationFrame(refreshMapSize);
    });
    mediaMobile.addEventListener('change', () => { refreshMapSize(); preview.hidden = true; });
    document.getElementById('locate-me').addEventListener('click', () => {
        if (!navigator.geolocation) { setMessage('Location isn’t available in this browser. Search for an area instead.', true); return; }
        setMessage('Your browser will ask for location permission.');
        navigator.geolocation.getCurrentPosition(position => {
            form.elements.Location.value = '';
            form.elements.ProvinceId.value = '';
            lastLocation = ''; lastProvince = '';
            const lat = position.coords.latitude, lng = position.coords.longitude;
            map.setView([lat, lng], 13, { animate: false });
            clearTimeout(debounceTimer); search();
        }, () => setMessage('We couldn’t use your location. Choose a city, township or suburb instead.'), { enableHighAccuracy: false, timeout: 10000, maximumAge: 60000 });
    });

    const suppliedBounds = ['South', 'West', 'North', 'East'].map(key => Number(urlState.get(key)));
    if (['South', 'West', 'North', 'East'].every(key => urlState.has(key)) && suppliedBounds.every(Number.isFinite)
        && suppliedBounds[0] >= -90 && suppliedBounds[2] <= 90 && suppliedBounds[1] >= -180 && suppliedBounds[3] <= 180
        && suppliedBounds[0] < suppliedBounds[2] && suppliedBounds[1] < suppliedBounds[3]) {
        map.fitBounds([[suppliedBounds[0], suppliedBounds[1]], [suppliedBounds[2], suppliedBounds[3]]], { animate: false });
        lastLocation = form.elements.Location.value.trim(); lastProvince = form.elements.ProvinceId.value;
    } else if (form.elements.AccommodationTypeId.value && !form.elements.Location.value) {
        map.fitBounds([[-35.5, 16], [-22, 33.5]], { animate: false });
    }
    submitSearch();
})();
