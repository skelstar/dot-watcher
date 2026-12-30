import { useEffect, type RefObject } from 'react'
// maplibre-gl has no default export (unlike mapbox-gl) — named imports only.
import { MapLibreMap, LngLatBounds, type GeoJSONSource } from 'maplibre-gl'
import { WAYPOINT_LAYER_ID } from './useWaypointLayer.ts'

const SOURCE_ID = 'gpx-route'
const LAYER_ID = 'gpx-route-line'
const ARROW_LAYER_ID = 'gpx-route-arrows'
const ARROW_IMAGE_ID = 'gpx-route-arrow-icon'
const ENDPOINTS_SOURCE_ID = 'gpx-route-endpoints'
const ENDPOINTS_LAYER_ID = 'gpx-route-endpoints-layer'
const START_IMAGE_ID = 'gpx-route-start-icon'
const FINISH_IMAGE_ID = 'gpx-route-finish-icon'

// A simple right-pointing triangle, drawn at runtime so the arrow doesn't depend on whatever
// icons happen to ship in the active style's sprite sheet (e.g. Mapbox's old streets-v12 had no
// "triangle-11", and the LINZ topographic style carries no sprite sheet of its own at all).
function makeArrowImage(): { width: number; height: number; data: Uint8Array } {
  const size = 16
  const canvas = document.createElement('canvas')
  canvas.width = size
  canvas.height = size
  const ctx = canvas.getContext('2d')!
  ctx.fillStyle = '#fff' // white, so it stands out on the orange route line
  ctx.beginPath()
  ctx.moveTo(2, 3)
  ctx.lineTo(14, 8)
  ctx.lineTo(2, 13)
  ctx.closePath()
  ctx.fill()
  const { data } = ctx.getImageData(0, 0, size, size)
  return { width: size, height: size, data: new Uint8Array(data.buffer) }
}

// A solid green dot with a white ring, matching the runner-marker style elsewhere in the app.
function makeStartImage(): { width: number; height: number; data: Uint8Array } {
  const size = 26 // 20 * 1.3
  const canvas = document.createElement('canvas')
  canvas.width = size
  canvas.height = size
  const ctx = canvas.getContext('2d')!
  ctx.beginPath()
  ctx.arc(size / 2, size / 2, 8 * 1.3, 0, Math.PI * 2)
  ctx.fillStyle = '#fff'
  ctx.fill()
  ctx.beginPath()
  ctx.arc(size / 2, size / 2, 6 * 1.3, 0, Math.PI * 2)
  ctx.fillStyle = '#16a34a'
  ctx.fill()
  const { data } = ctx.getImageData(0, 0, size, size)
  return { width: size, height: size, data: new Uint8Array(data.buffer) }
}

// A checkered finish flag on a pole, drawn at runtime for the same sprite-independence reason as
// the arrow/start icons above.
function makeFinishImage(): { width: number; height: number; data: Uint8Array } {
  const size = 26 // 20 * 1.3
  const canvas = document.createElement('canvas')
  canvas.width = size
  canvas.height = size
  const ctx = canvas.getContext('2d')!

  // Pole, running up from the point (bottom-center) to the top of the flag.
  ctx.strokeStyle = '#334155'
  ctx.lineWidth = 1.5 * 1.3
  ctx.beginPath()
  ctx.moveTo(3.9, 24.7)
  ctx.lineTo(3.9, 2.6)
  ctx.stroke()

  // Flag body.
  const flagLeft = 3.9
  const flagTop = 2.6
  const flagWidth = 14 * 1.3
  const flagHeight = 9 * 1.3
  ctx.save()
  ctx.beginPath()
  ctx.rect(flagLeft, flagTop, flagWidth, flagHeight)
  ctx.clip()

  const checkSize = flagWidth / 4
  for (let row = 0; row < flagHeight / checkSize + 1; row++) {
    for (let col = 0; col < 4; col++) {
      const isDark = (row + col) % 2 === 0
      ctx.fillStyle = isDark ? '#0f172a' : '#fff'
      ctx.fillRect(flagLeft + col * checkSize, flagTop + row * checkSize, checkSize, checkSize)
    }
  }
  ctx.restore()

  const { data } = ctx.getImageData(0, 0, size, size)
  return { width: size, height: size, data: new Uint8Array(data.buffer) }
}

export function useRouteLayer(
  mapRef: RefObject<MapLibreMap | null>,
  coordinates: [number, number][] | null,
  // Runner positions take priority once they exist (useRunnerMarkers fits to those); this only
  // claims the viewport while there's nothing else to show, e.g. before a run has started.
  fitToRoute = false,
) {
  useEffect(() => {
    const map = mapRef.current
    if (!map) return

    function applyRoute() {
      const source = map!.getSource(SOURCE_ID) as GeoJSONSource | undefined
      const data: GeoJSON.Feature<GeoJSON.LineString> = {
        type: 'Feature',
        properties: {},
        geometry: { type: 'LineString', coordinates: coordinates ?? [] },
      }

      const endpointsSource = map!.getSource(ENDPOINTS_SOURCE_ID) as GeoJSONSource | undefined
      const endpointsData: GeoJSON.FeatureCollection<GeoJSON.Point> = {
        type: 'FeatureCollection',
        features: coordinates && coordinates.length > 1
          ? [
              { type: 'Feature', properties: { icon: START_IMAGE_ID }, geometry: { type: 'Point', coordinates: coordinates[0] } },
              { type: 'Feature', properties: { icon: FINISH_IMAGE_ID }, geometry: { type: 'Point', coordinates: coordinates[coordinates.length - 1] } },
            ]
          : [],
      }

      if (fitToRoute && coordinates && coordinates.length > 1) {
        const bounds = coordinates.reduce(
          (b, c) => b.extend(c),
          new LngLatBounds(coordinates[0], coordinates[0]),
        )
        map!.fitBounds(bounds, { padding: 80, maxZoom: 16, duration: 0 })
      }

      if (source) {
        source.setData(data)
        endpointsSource?.setData(endpointsData)
        return
      }

      if (!map!.hasImage(ARROW_IMAGE_ID)) map!.addImage(ARROW_IMAGE_ID, makeArrowImage())
      if (!map!.hasImage(START_IMAGE_ID)) map!.addImage(START_IMAGE_ID, makeStartImage())
      if (!map!.hasImage(FINISH_IMAGE_ID)) map!.addImage(FINISH_IMAGE_ID, makeFinishImage())

      // Under the file's waypoints, if they are on the map already.
      const above = map!.getLayer(WAYPOINT_LAYER_ID) ? WAYPOINT_LAYER_ID : undefined
      map!.addSource(SOURCE_ID, { type: 'geojson', data })
      map!.addLayer({
        id: LAYER_ID,
        type: 'line',
        source: SOURCE_ID,
        layout: { 'line-join': 'round', 'line-cap': 'round' },
        paint: { 'line-color': '#fc4c02', 'line-width': 5, 'line-opacity': 0.9 },
      }, above)
      // Repeats an arrow icon along the line, auto-oriented to match its direction (symbol-placement:
      // 'line' + rotation-alignment: 'map' rotates each icon to the line's local bearing), so viewers
      // can see which way the route runs without relying on a start/end marker.
      map!.addLayer({
        id: ARROW_LAYER_ID,
        type: 'symbol',
        source: SOURCE_ID,
        layout: {
          'symbol-placement': 'line',
          'symbol-spacing': 200,
          'icon-image': ARROW_IMAGE_ID,
          'icon-size': 1,
          'icon-rotation-alignment': 'map',
          'icon-allow-overlap': true,
          'icon-ignore-placement': true,
        },
        paint: { 'icon-opacity': 0.9 },
      }, above)

      map!.addSource(ENDPOINTS_SOURCE_ID, { type: 'geojson', data: endpointsData })
      // A green dot for the start and a checkered finish-flag icon for the end, each point
      // carrying which icon to use via its 'icon' property so one layer covers both.
      map!.addLayer({
        id: ENDPOINTS_LAYER_ID,
        type: 'symbol',
        source: ENDPOINTS_SOURCE_ID,
        layout: {
          'icon-image': ['get', 'icon'],
          'icon-size': 1,
          'icon-anchor': ['case', ['==', ['get', 'icon'], FINISH_IMAGE_ID], 'bottom-left', 'center'],
          'icon-allow-overlap': true,
          'icon-ignore-placement': true,
        },
      }, above)
    }

    // 'style.load' fires both for the map's initial style and for every later map.setStyle()
    // call (the MapStyleToggle button) — either way, the previous style's sources/layers/images
    // are gone and applyRoute() needs to run again. Listening here (rather than the one-shot
    // 'load' event, which only ever fires once) is what makes the route survive a style switch.
    // A style swap wipes and reloads even a style that's already loaded, so isStyleLoaded() alone
    // can't tell us whether applyRoute() has already run for the *current* style — call it once
    // up front if ready, then let the listener re-run it after every future style load.
    // isStyleLoaded() is also false while any tile or terrain source is still loading, which on a map that
    // follows a moving dot is most of the time: gating on it skipped the route whenever it arrived mid-load,
    // and nothing fired later to draw it. So try regardless (adding a source only throws while the style
    // itself is still loading) and, if that happens, try again when the map is next idle.
    function tryApply() {
      try {
        applyRoute()
      } catch {
        map!.once('idle', tryApply)
      }
    }
    tryApply()
    map.on('style.load', tryApply)
    return () => {
      map.off('style.load', tryApply)
      map.off('idle', tryApply)
    }
  }, [mapRef, coordinates, fitToRoute])

  useEffect(() => {
    const map = mapRef.current
    return () => {
      if (!map || !map.getStyle()) return
      if (map.getLayer(ENDPOINTS_LAYER_ID)) map.removeLayer(ENDPOINTS_LAYER_ID)
      if (map.getLayer(ARROW_LAYER_ID)) map.removeLayer(ARROW_LAYER_ID)
      if (map.getLayer(LAYER_ID)) map.removeLayer(LAYER_ID)
      if (map.getSource(ENDPOINTS_SOURCE_ID)) map.removeSource(ENDPOINTS_SOURCE_ID)
      if (map.getSource(SOURCE_ID)) map.removeSource(SOURCE_ID)
      if (map.hasImage(ARROW_IMAGE_ID)) map.removeImage(ARROW_IMAGE_ID)
      if (map.hasImage(START_IMAGE_ID)) map.removeImage(START_IMAGE_ID)
      if (map.hasImage(FINISH_IMAGE_ID)) map.removeImage(FINISH_IMAGE_ID)
    }
  }, [mapRef])
}
