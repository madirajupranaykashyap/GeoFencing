import { isPlatformBrowser } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { AfterViewInit, Component, ElementRef, Inject, OnDestroy, PLATFORM_ID, ViewChild } from '@angular/core';
import type * as LeafletNamespace from 'leaflet';

interface FencePoint {
  lat: number;
  lng: number;
}

interface Fence {
  id: number;
  name: string;
  points: FencePoint[];
  createdUtc: string;
  updatedUtc: string;
}

@Component({
  selector: 'app-home',
  templateUrl: './home.component.html',
  styleUrls: ['./home.component.css'],
})
export class HomeComponent implements AfterViewInit, OnDestroy {
  @ViewChild('mapContainer', { static: false }) mapContainer?: ElementRef<HTMLDivElement>;

  accuracyMeters: number | null = null;
  errorMessage = '';
  fenceError = '';
  fenceName = '';
  fences: Fence[] = [];
  geofenceStatus: 'inside' | 'outside' | 'unknown' = 'unknown';
  hasLocation = false;
  isDrawing = false;
  isLocating = true;
  isSavingFence = false;
  lastUpdatedLabel = 'Waiting for location permission...';
  latitude: number | null = null;
  longitude: number | null = null;
  warningMessage = '';

  private readonly isBrowser: boolean;
  activeFenceId: number | null = null;
  private accuracyCircle?: LeafletNamespace.Circle;
  private draftFenceLayer?: LeafletNamespace.Polygon;
  private draftFenceLine?: LeafletNamespace.Polyline;
  private draftFenceMarkers: LeafletNamespace.CircleMarker[] = [];
  draftFencePoints: FencePoint[] = [];
  private fenceLayers = new Map<number, LeafletNamespace.Polygon>();
  private leaflet?: typeof LeafletNamespace;
  private map?: LeafletNamespace.Map;
  private marker?: LeafletNamespace.Marker;
  private watchId: number | null = null;
  private hasCenteredOnUser = false;

  constructor(
    private readonly http: HttpClient,
    @Inject(PLATFORM_ID) platformId: object
  ) {
    this.isBrowser = isPlatformBrowser(platformId);
  }

  get canFinishFence(): boolean {
    return this.isDrawing && this.draftFencePoints.length >= 3;
  }

  get hasSavedFence(): boolean {
    return this.activeFenceId !== null;
  }

  get drawingMessage(): string {
    if (!this.isDrawing) {
      return '';
    }

    if (this.draftFencePoints.length === 0) {
      return 'Drawing started. Click on the map to place the first fence point.';
    }

    if (this.draftFencePoints.length < 3) {
      return `Point ${this.draftFencePoints.length} added. Add ${
        3 - this.draftFencePoints.length
      } more point${this.draftFencePoints.length === 2 ? '' : 's'} to finish the fence.`;
    }

    return 'Fence shape ready. Double-click the map or use "Finish fence".';
  }

  async ngAfterViewInit(): Promise<void> {
    if (!this.isBrowser || !this.mapContainer) {
      return;
    }

    await this.initializeMap();
    this.registerMapInteractions();
    this.loadFences();
    this.startLocationTracking();
  }

  ngOnDestroy(): void {
    if (this.watchId !== null && this.isBrowser) {
      navigator.geolocation.clearWatch(this.watchId);
    }

    this.map?.remove();
  }

  startFenceDrawing(): void {
    this.isDrawing = true;
    this.fenceError = '';
    this.warningMessage = '';
    this.draftFencePoints = [];
    this.fenceName = this.fenceName.trim();
    this.clearDraftLayers();
  }

  finishFenceDrawing(): void {
    if (!this.canFinishFence || !this.leaflet || !this.map) {
      return;
    }

    this.isDrawing = false;
    this.renderDraftFence();
  }

  cancelFenceDrawing(): void {
    this.isDrawing = false;
    this.draftFencePoints = [];
    this.fenceError = '';
    this.clearDraftLayers();
  }

  saveFence(): void {
    const fenceName = this.fenceName.trim();

    if (!fenceName) {
      this.fenceError = 'Give the fence a name before saving it.';
      return;
    }

    if (this.draftFencePoints.length < 3) {
      this.fenceError = 'Add at least three points to create a fence.';
      return;
    }

    this.isSavingFence = true;
    this.fenceError = '';

    this.http
      .post<Fence>('/api/fences', {
        name: fenceName,
        points: this.draftFencePoints,
      })
      .subscribe({
        next: (savedFence) => {
          this.isSavingFence = false;
          this.upsertFence(savedFence);
          this.selectFence(savedFence.id);
          this.warningMessage = '';
          this.cancelFenceDrawing();
        },
        error: () => {
          this.isSavingFence = false;
          this.fenceError = 'Unable to save the fence right now.';
        },
      });
  }

  selectFence(fenceId: number): void {
    this.activeFenceId = fenceId;

    for (const [id, layer] of this.fenceLayers.entries()) {
      layer.setStyle(this.getFenceStyle(id === fenceId));
    }

    const activeFence = this.fences.find((fence) => fence.id === fenceId);
    if (activeFence) {
      this.fenceName = activeFence.name;

      if (this.map) {
        const bounds = this.leaflet!.latLngBounds(activeFence.points.map((point) => [point.lat, point.lng]));
        this.map.fitBounds(bounds.pad(0.2));
      }
    }

    this.evaluateGeofence();
  }

  recenterOnUser(): void {
    if (!this.map || this.latitude === null || this.longitude === null) {
      return;
    }

    this.map.flyTo([this.latitude, this.longitude], Math.max(this.map.getZoom(), 17), {
      duration: 1.2,
    });
  }

  private async initializeMap(): Promise<void> {
    const L = await import('leaflet');

    this.leaflet = L;

    const streetLayer = L.tileLayer('https://{s}.tile.openstreetmap.org/{z}/{x}/{y}.png', {
      attribution: '&copy; OpenStreetMap contributors',
      maxZoom: 19,
    });

    const satelliteLayer = L.tileLayer(
      'https://server.arcgisonline.com/ArcGIS/rest/services/World_Imagery/MapServer/tile/{z}/{y}/{x}',
      {
        attribution: 'Tiles &copy; Esri',
        maxZoom: 19,
      }
    );

    this.map = L.map(this.mapContainer!.nativeElement, {
      center: [20.5937, 78.9629],
      zoom: 5,
      layers: [satelliteLayer],
      zoomControl: true,
      doubleClickZoom: false,
    });

    this.mapContainer!.nativeElement.classList.remove('map-shell__map--drawing');

    L.control
      .layers(
        {
          Street: streetLayer,
          Satellite: satelliteLayer,
        },
        {},
        { position: 'topright' }
      )
      .addTo(this.map);
  }

  private registerMapInteractions(): void {
    if (!this.map) {
      return;
    }

    this.map.on('click', (event: LeafletNamespace.LeafletMouseEvent) => {
      if (!this.isDrawing) {
        return;
      }

      this.draftFencePoints = [
        ...this.draftFencePoints,
        { lat: event.latlng.lat, lng: event.latlng.lng },
      ];

      this.renderDraftFence();
    });

    this.map.on('dblclick', () => {
      if (this.canFinishFence) {
        this.finishFenceDrawing();
      }
    });
  }

  private loadFences(): void {
    this.http.get<Fence[]>('/api/fences').subscribe({
      next: (fences) => {
        this.fences = fences;
        this.renderSavedFences();

        if (fences.length > 0) {
          this.selectFence(fences[0].id);
        }
      },
      error: () => {
        this.fenceError = 'Unable to load saved fences from the server.';
      },
    });
  }

  private renderSavedFences(): void {
    if (!this.leaflet || !this.map) {
      return;
    }

    for (const layer of this.fenceLayers.values()) {
      this.map.removeLayer(layer);
    }

    this.fenceLayers.clear();

    for (const fence of this.fences) {
      const polygon = this.leaflet
        .polygon(
          fence.points.map((point) => [point.lat, point.lng]),
          this.getFenceStyle(fence.id === this.activeFenceId)
        )
        .addTo(this.map);

      polygon.bindPopup(fence.name);
      polygon.on('click', () => this.selectFence(fence.id));
      this.fenceLayers.set(fence.id, polygon);
    }
  }

  private renderDraftFence(): void {
    if (!this.leaflet || !this.map) {
      return;
    }

    const L = this.leaflet;
    const map = this.map;

    if (this.draftFencePoints.length === 0) {
      this.clearDraftLayers();
      return;
    }

    const latLngs = this.draftFencePoints.map((point) => [point.lat, point.lng]) as LeafletNamespace.LatLngExpression[];

    if (!this.draftFenceLine) {
      this.draftFenceLine = L.polyline(latLngs, {
        color: '#f59e0b',
        dashArray: '8 6',
        weight: 3,
      }).addTo(map);
    } else {
      this.draftFenceLine.setLatLngs(latLngs);
    }

    while (this.draftFenceMarkers.length > this.draftFencePoints.length) {
      const marker = this.draftFenceMarkers.pop();
      if (marker) {
        this.map.removeLayer(marker);
      }
    }

    this.draftFencePoints.forEach((point, index) => {
      const latLng: LeafletNamespace.LatLngExpression = [point.lat, point.lng];
      const marker = this.draftFenceMarkers[index];

      if (marker) {
        marker.setLatLng(latLng);
        return;
      }

      this.draftFenceMarkers.push(
        L.circleMarker(latLng, {
          radius: 6,
          color: '#92400e',
          fillColor: '#fbbf24',
          fillOpacity: 1,
          weight: 2,
        }).addTo(map)
      );
    });

    if (this.draftFencePoints.length >= 3 && !this.isDrawing) {
      if (!this.draftFenceLayer) {
        this.draftFenceLayer = L.polygon(latLngs, {
          color: '#f59e0b',
          fillColor: '#fbbf24',
          fillOpacity: 0.22,
          dashArray: '8 6',
          weight: 2,
        }).addTo(map);
      } else {
        this.draftFenceLayer.setLatLngs(latLngs);
      }
    } else if (this.draftFenceLayer) {
      this.map.removeLayer(this.draftFenceLayer);
      this.draftFenceLayer = undefined;
    }

    this.mapContainer?.nativeElement.classList.toggle('map-shell__map--drawing', this.isDrawing);
  }

  private clearDraftLayers(): void {
    if (!this.map) {
      return;
    }

    if (this.draftFenceLayer) {
      this.map.removeLayer(this.draftFenceLayer);
      this.draftFenceLayer = undefined;
    }

    if (this.draftFenceLine) {
      this.map.removeLayer(this.draftFenceLine);
      this.draftFenceLine = undefined;
    }

    this.draftFenceMarkers.forEach((marker) => this.map?.removeLayer(marker));
    this.draftFenceMarkers = [];
    this.mapContainer?.nativeElement.classList.remove('map-shell__map--drawing');
  }

  private startLocationTracking(): void {
    if (!this.isBrowser || !this.map) {
      return;
    }

    if (!('geolocation' in navigator)) {
      this.isLocating = false;
      this.errorMessage = 'Geolocation is not supported in this browser.';
      this.lastUpdatedLabel = 'Location tracking unavailable';
      return;
    }

    this.watchId = navigator.geolocation.watchPosition(
      ({ coords, timestamp }) => {
        this.isLocating = false;
        this.hasLocation = true;
        this.errorMessage = '';
        this.latitude = coords.latitude;
        this.longitude = coords.longitude;
        this.accuracyMeters = Math.round(coords.accuracy);
        this.lastUpdatedLabel = new Date(timestamp).toLocaleTimeString();

        this.renderUserLocation(coords.latitude, coords.longitude, coords.accuracy);
        this.evaluateGeofence();
      },
      (error) => {
        this.isLocating = false;
        this.hasLocation = false;
        this.errorMessage = this.getGeolocationError(error);
        this.lastUpdatedLabel = 'Location permission is required';
      },
      {
        enableHighAccuracy: true,
        timeout: 15000,
        maximumAge: 0,
      }
    );
  }

  private renderUserLocation(latitude: number, longitude: number, accuracy: number): void {
    if (!this.leaflet || !this.map) {
      return;
    }

    const position: LeafletNamespace.LatLngExpression = [latitude, longitude];

    if (!this.marker) {
      const icon = this.leaflet.divIcon({
        className: 'live-location-marker',
        html: '<span class="live-location-marker__dot"></span>',
        iconSize: [24, 24],
        iconAnchor: [12, 12],
      });

      this.marker = this.leaflet.marker(position, { icon }).addTo(this.map);
      this.marker.bindPopup('Your live location');
    } else {
      this.marker.setLatLng(position);
    }

    if (!this.accuracyCircle) {
      this.accuracyCircle = this.leaflet
        .circle(position, {
          radius: accuracy,
          color: '#0f766e',
          fillColor: '#14b8a6',
          fillOpacity: 0.15,
          weight: 1,
        })
        .addTo(this.map);
    } else {
      this.accuracyCircle.setLatLng(position);
      this.accuracyCircle.setRadius(accuracy);
    }

    if (!this.hasCenteredOnUser) {
      this.map.setView(position, 17);
      this.hasCenteredOnUser = true;
    }
  }

  private evaluateGeofence(): void {
    const activeFence = this.fences.find((fence) => fence.id === this.activeFenceId);

    if (!activeFence || this.latitude === null || this.longitude === null) {
      this.geofenceStatus = 'unknown';
      return;
    }

    const isInside = this.isPointInsidePolygon(
      { lat: this.latitude, lng: this.longitude },
      activeFence.points
    );

    const nextStatus: 'inside' | 'outside' = isInside ? 'inside' : 'outside';

    if (this.geofenceStatus === 'inside' && nextStatus === 'outside') {
      this.warningMessage = `Warning: you moved outside "${activeFence.name}".`;
      window.alert(this.warningMessage);
    } else if (this.geofenceStatus === 'outside' && nextStatus === 'inside') {
      this.warningMessage = `You are back inside "${activeFence.name}".`;
    } else if (nextStatus === 'inside') {
      this.warningMessage = '';
    }

    this.geofenceStatus = nextStatus;
  }

  private isPointInsidePolygon(point: FencePoint, polygon: FencePoint[]): boolean {
    let inside = false;

    for (let i = 0, j = polygon.length - 1; i < polygon.length; j = i++) {
      const xi = polygon[i].lng;
      const yi = polygon[i].lat;
      const xj = polygon[j].lng;
      const yj = polygon[j].lat;

      const intersects =
        yi > point.lat !== yj > point.lat &&
        point.lng < ((xj - xi) * (point.lat - yi)) / (yj - yi) + xi;

      if (intersects) {
        inside = !inside;
      }
    }

    return inside;
  }

  private upsertFence(savedFence: Fence): void {
    const existingIndex = this.fences.findIndex((fence) => fence.id === savedFence.id);

    if (existingIndex >= 0) {
      this.fences = this.fences.map((fence) => (fence.id === savedFence.id ? savedFence : fence));
    } else {
      this.fences = [savedFence, ...this.fences];
    }

    this.renderSavedFences();
  }

  private getFenceStyle(isActive: boolean): LeafletNamespace.PolylineOptions {
    return {
      color: isActive ? '#dc2626' : '#2563eb',
      fillColor: isActive ? '#f87171' : '#60a5fa',
      fillOpacity: isActive ? 0.18 : 0.12,
      weight: isActive ? 3 : 2,
    };
  }

  private getGeolocationError(error: GeolocationPositionError): string {
    switch (error.code) {
      case error.PERMISSION_DENIED:
        return 'Location permission was denied. Allow access to show your live marker.';
      case error.POSITION_UNAVAILABLE:
        return 'Your position is currently unavailable. Check GPS or network access.';
      case error.TIMEOUT:
        return 'Location lookup timed out. Try again from a stronger signal area.';
      default:
        return 'Unable to retrieve the current location.';
    }
  }
}
