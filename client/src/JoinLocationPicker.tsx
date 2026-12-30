import { useEffect, useRef, useState } from 'react'
import { Map as MapLibreMap, LngLatBounds, Marker, type GeoJSONSource, type StyleSpecification } from 'maplibre-gl'
import 'maplibre-gl/dist/maplibre-gl.css'
import type { GpxWaypoint } from './gpx.ts'
import { useWaypointLayer } from './useWaypointLayer.ts'

// A small map for the admin Groups tab: click (or drag the pin) to choose a group's join location, with the
// join area drawn around it. OpenStreetMap tiles rather than the LINZ styles the rest of the site uses, since
// LINZ only covers New Zealand and test groups are often wherever the simulators are (Apple Park by default).
// Admin-only and low volume, which OpenStreetMap's tile policy allows with the attribution shown.

export const OSM_STYLE: StyleSpecification = {
  version: 8,
  sources: {
    osm: {
      type: 'raster',
      tiles: ['https://tile.openstreetmap.org/{z}/{x}/{y}.png'],
      tileSize: 256,
      maxzoom: 19,
      attribution: '© <a href="https://www.openstreetmap.org/copyright" target="_blank" rel="noopener">OpenStreetMap</a> contributors',
    },
  },
  layers: [{ id: 'osm', type: 'raster', source: 'osm' }],
}

/** Where the iOS Simulator puts a phone unless told otherwise. */
export const SIMULATOR_DEFAULT = { latitude: 37.3349, longitude: -122.009 }

// Where the map opens with no join location yet: Aro Street, Wellington, close in.
const FALLBACK_CENTER: [number, number] = [174.769344, -41.295788]
const FALLBACK_ZOOM = 16

export interface LatLon { latitude: number; longitude: number }

/**
 * `route` is an optional GPX track ([longitude, latitude] pairs) drawn on the map and fitted into view, with the file's
 * `waypoints`. `placing` is whether clicking the map chooses the join location, on a waypoint too; off, it's a plain map
 * whose waypoints open when clicked (the create page shows a route without a join area).
 */
export default function JoinLocationPicker({ value, radiusMeters, onChange, route = null, waypoints = null, placing = true }: {
  value: LatLon | null
  radiusMeters: number
  onChange: (point: LatLon) => void
  route?: [number, number][] | null
  waypoints?: GpxWaypoint[] | null
  placing?: boolean
}) {
  const containerRef = useRef<HTMLDivElement>(null)
  const mapRef = useRef<MapLibreMap | null>(null)
  const markerRef = useRef<Marker | null>(null)
  const [loaded, setLoaded] = useState(false)
  // The latest props for the map's event handlers, which are set up once.
  const onChangeRef = useRef(onChange)
  onChangeRef.current = onChange
  const areaRef = useRef({ value, radiusMeters })
  areaRef.current = { value, radiusMeters }
  const routeRef = useRef(route)
  routeRef.current = route
  const placingRef = useRef(placing)
  placingRef.current = placing

  useEffect(() => {
    if (!containerRef.current) return
    const map = new MapLibreMap({
      container: containerRef.current,
      style: OSM_STYLE,
      center: value ? [value.longitude, value.latitude] : FALLBACK_CENTER,
      zoom: value ? 16 : FALLBACK_ZOOM,
    })
    map.on('load', () => {
      map.addSource('area', { type: 'geojson', data: emptyArea() })
      map.addLayer({ id: 'area-fill', type: 'fill', source: 'area', paint: { 'fill-color': '#facc15', 'fill-opacity': 0.3 } })
      map.addLayer({ id: 'area-line', type: 'line', source: 'area', paint: { 'line-color': '#a16207', 'line-width': 1.5 } })
      drawArea(map, areaRef.current.value, areaRef.current.radiusMeters)
      // The route goes over the area, with a white edge so it reads on the yellow and on the map.
      map.addSource('route', { type: 'geojson', data: emptyArea() })
      map.addLayer({ id: 'route-casing', type: 'line', source: 'route', layout: { 'line-cap': 'round', 'line-join': 'round' }, paint: { 'line-color': '#fff', 'line-width': 7 } })
      map.addLayer({ id: 'route-line', type: 'line', source: 'route', layout: { 'line-cap': 'round', 'line-join': 'round' }, paint: { 'line-color': '#D0282F', 'line-width': 4 } })
      drawRoute(map, routeRef.current)
      setLoaded(true)
    })
    map.on('click', e => {
      if (placingRef.current) onChangeRef.current({ latitude: round(e.lngLat.lat), longitude: round(e.lngLat.lng) })
    })
    mapRef.current = map
    return () => {
      map.remove()
      mapRef.current = null
      markerRef.current = null
    }
  }, []) // Made once; the effect below follows the value and radius.

  // The pin and the area follow the chosen point and radius.
  useEffect(() => {
    const map = mapRef.current
    if (!map) return
    if (!value) {
      markerRef.current?.remove()
      markerRef.current = null
    } else {
      if (!markerRef.current) {
        markerRef.current = new Marker({ element: pinElement(), anchor: 'bottom', offset: [0, PIN_H - PIN_TIP_Y], draggable: true })
          .setLngLat([value.longitude, value.latitude])
          .addTo(map)
        markerRef.current.on('dragend', () => {
          const at = markerRef.current!.getLngLat()
          onChangeRef.current({ latitude: round(at.lat), longitude: round(at.lng) })
        })
      } else {
        markerRef.current.setLngLat([value.longitude, value.latitude])
      }
      // Off screen (a preset, or typed numbers): bring it into view.
      if (!map.getBounds().contains([value.longitude, value.latitude])) {
        map.jumpTo({ center: [value.longitude, value.latitude], zoom: Math.max(map.getZoom(), 15) })
      }
    }
    // Before the map has loaded there's no source yet; the load handler draws it then.
    drawArea(map, value, radiusMeters)
  }, [value, radiusMeters])

  // The cursor says whether a click does anything.
  useEffect(() => {
    const map = mapRef.current
    if (map) map.getCanvas().style.cursor = placing ? 'crosshair' : ''
  }, [placing])

  // Once the layers they go over are there.
  useWaypointLayer(mapRef, loaded ? waypoints : null, !placing)

  // A new route is drawn and brought into view.
  useEffect(() => {
    const map = mapRef.current
    if (map) drawRoute(map, route)
  }, [route])

  return <div ref={containerRef} style={{ width: '100%', height: 280, borderRadius: 8, overflow: 'hidden' }} />
}

/**
 * The phone's map pin (MessagePinMarker in ios/DotWatcher/DotWatcher/MapMessagePins.swift) at 1.65 times its size: a
 * drawing pin with a red head and a short white shine, on a dark pointed needle, upright with the needle's tip on the
 * spot. The marker is anchored at the bottom, nudged down by the little space under the tip.
 */
const PIN_W = 34
const PIN_H = 48
const PIN_TIP_Y = 46.2

function pinElement(): HTMLElement {
  const el = document.createElement('div')
  el.style.cursor = 'grab'
  el.innerHTML = `<svg width="${PIN_W}" height="${PIN_H}" viewBox="0 0 ${PIN_W} ${PIN_H}" aria-hidden="true"
      style="display:block;overflow:visible;filter:drop-shadow(0 1.5px 2px rgba(0,0,0,.35))">
    <path d="M13.7 26.4 H20.3 V39.6 L17 46.2 L13.7 39.6 Z" fill="#262626"/>
    <circle cx="17" cy="15" r="13" fill="#E02D2D" stroke="#fff" stroke-opacity=".9" stroke-width="2"/>
    <path d="M9.2 11.9 A8.4 8.4 0 0 1 15.4 6.75" fill="none" stroke="#fff" stroke-width="3.3" stroke-linecap="round"/>
  </svg>`
  return el
}

function drawRoute(map: MapLibreMap, route: [number, number][] | null) {
  const source = map.getSource('route') as GeoJSONSource | undefined
  if (!source) return // not loaded yet; the load handler draws it then
  if (!route || route.length < 2) {
    source.setData(emptyArea())
    return
  }
  source.setData({ type: 'Feature', properties: {}, geometry: { type: 'LineString', coordinates: route } })
  const bounds = route.reduce((b, c) => b.extend(c), new LngLatBounds(route[0], route[0]))
  map.fitBounds(bounds, { padding: 40, duration: 0, maxZoom: 17 })
}

function drawArea(map: MapLibreMap, value: LatLon | null, radiusMeters: number) {
  (map.getSource('area') as GeoJSONSource | undefined)?.setData(value ? circle(value, radiusMeters) : emptyArea())
}

// Six decimal places is about 10 cm, plenty for a join location.
function round(n: number): number {
  return Math.round(n * 1e6) / 1e6
}

function emptyArea(): GeoJSON.FeatureCollection {
  return { type: 'FeatureCollection', features: [] }
}

/** The join area as a 64-sided polygon, close enough to a circle at these sizes. */
function circle(center: LatLon, radiusMeters: number): GeoJSON.Feature<GeoJSON.Polygon> {
  const metresPerDegreeLat = 111_320
  const metresPerDegreeLon = metresPerDegreeLat * Math.cos((center.latitude * Math.PI) / 180)
  const ring: [number, number][] = []
  for (let i = 0; i <= 64; i++) {
    const angle = (i / 64) * 2 * Math.PI
    ring.push([
      center.longitude + (radiusMeters * Math.cos(angle)) / metresPerDegreeLon,
      center.latitude + (radiusMeters * Math.sin(angle)) / metresPerDegreeLat,
    ])
  }
  return { type: 'Feature', properties: {}, geometry: { type: 'Polygon', coordinates: [ring] } }
}
