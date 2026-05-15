import { GeofenceService } from './geofence.service';

describe('GeofenceService', () => {
  let service: GeofenceService;

  beforeEach(() => {
    service = new GeofenceService();
  });

  it('returns true when point is inside polygon', () => {
    const polygon = [
      { lat: 12.0, lng: 77.0 },
      { lat: 12.0, lng: 78.0 },
      { lat: 13.0, lng: 78.0 },
      { lat: 13.0, lng: 77.0 },
    ];

    const result = service.isPointInsidePolygon({ lat: 12.5, lng: 77.5 }, polygon);

    expect(result).toBeTrue();
  });

  it('returns false when point is outside polygon', () => {
    const polygon = [
      { lat: 12.0, lng: 77.0 },
      { lat: 12.0, lng: 78.0 },
      { lat: 13.0, lng: 78.0 },
      { lat: 13.0, lng: 77.0 },
    ];

    const result = service.isPointInsidePolygon({ lat: 14.0, lng: 79.0 }, polygon);

    expect(result).toBeFalse();
  });
});
