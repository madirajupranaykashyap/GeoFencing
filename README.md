# GeoFencing

GeoFencing is an ASP.NET Core + Angular application that lets you draw named polygon fences on a map, persist them in SQLite, and monitor whether the live device position is inside or outside the active fence.

## Tech Stack

- Backend: ASP.NET Core (.NET 9), SQLite
- Frontend: Angular 15, Leaflet
- Persistence: local SQLite file at App_Data/geofencing.db

## Run Locally

Prerequisites:

- .NET SDK 9.x
- Node.js 18+

From the repository root:

```powershell
dotnet restore
dotnet run
```

The server starts on the URLs defined in Properties/launchSettings.json.
In development, SPA proxy launches the Angular dev server automatically.

## API

Base route: /api/fences

- GET /api/fences: returns all fences ordered by latest update
- GET /api/fences/latest: returns latest fence, or 404 when none exist
- POST /api/fences: creates or updates a fence by name

POST request body:

```json
{
	"name": "Warehouse perimeter",
	"points": [
		{ "lat": 12.9716, "lng": 77.5946 },
		{ "lat": 12.9725, "lng": 77.6120 },
		{ "lat": 12.9600, "lng": 77.6050 }
	]
}
```

Validation rules:

- name is required and max 100 characters
- at least 3 points are required
- maximum 500 points
- latitude must be in [-90, 90]
- longitude must be in [-180, 180]
- consecutive points cannot be identical

## Tests

- Backend tests: xUnit project at ClientApp/tests/GeoFencing.Tests
- Frontend tests: Karma/Jasmine specs under ClientApp/src

Run all backend tests:

```powershell
dotnet test
```

Run frontend tests:

```powershell
cd ClientApp
npm test
```