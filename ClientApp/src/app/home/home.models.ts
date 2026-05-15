export interface FencePoint {
  lat: number;
  lng: number;
}

export interface Fence {
  id: number;
  name: string;
  points: FencePoint[];
  createdUtc: string;
  updatedUtc: string;
}

export type GeofenceStatus = 'inside' | 'outside' | 'unknown';
