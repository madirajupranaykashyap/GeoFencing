# GeoFencing ClientApp

Angular frontend for drawing, selecting, and monitoring geofence polygons.

## Scripts

- npm start: run Angular dev server with HTTPS (used by ASP.NET SPA proxy)
- npm run build: production build
- npm run watch: development build in watch mode
- npm test: run Jasmine/Karma tests

## Architecture Notes

- Map rendering and user location are handled in home component
- API calls are isolated in home/fence-api.service.ts
- Point-in-polygon logic is isolated in home/geofence.service.ts

## Development

Run from this folder:

```powershell
npm install
npm start
```
