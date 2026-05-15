import { HttpClient } from '@angular/common/http';
import { Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { Fence, FencePoint } from './home.models';

@Injectable({ providedIn: 'root' })
export class FenceApiService {
  constructor(private readonly http: HttpClient) {}

  getAll(): Observable<Fence[]> {
    return this.http.get<Fence[]>('/api/fences');
  }

  save(name: string, points: FencePoint[]): Observable<Fence> {
    return this.http.post<Fence>('/api/fences', { name, points });
  }
}
