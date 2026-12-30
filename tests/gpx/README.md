# Sample GPX files

Shared by the Android (`GpxWaypointTest.kt`) and web (`client/src/gpx.test.ts`) tests, so both read waypoints the
same way. iOS has no test target; `GpxRouteParser.swift` must follow the same rules.

- `kinds.json`: a waypoint's `sym` and `type`, and the kind it should get. Its name never counts.
- `garmin-course.gpx`, `caltopo.gpx`, `hand-named.gpx`: written by hand in the style of those files, not real exports.
