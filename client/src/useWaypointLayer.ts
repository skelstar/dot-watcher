import { useEffect, type RefObject } from 'react'
import { Popup, type GeoJSONSource, type MapLibreMap, type MapMouseEvent } from 'maplibre-gl'
import type { GpxWaypoint, WaypointKind } from './gpx.ts'

const SOURCE_ID = 'gpx-waypoints'
/** The route's own layers go under this one (see useRouteLayer), whichever is added first. */
export const WAYPOINT_LAYER_ID = 'gpx-waypoints-layer'

const INK = '#3C4149'
const TILE_SIDE = 22
const DOT_SIDE = 10
/** How far from a waypoint's centre a click still counts as on it: a tile and a bit, so a finger finds the small dots. */
const CLICK_RADIUS = 18

// Glyphs on a 24 x 24 grid, matching the iPhone's (WaypointIcon.swift): a tent, a fork and knife, and a drop.
const GLYPHS: Record<Exclude<WaypointKind, 'other'>, string> = {
  aid: 'M12 3 L22.5 21 H1.5 Z M12 12.5 L7.5 21 H16.5 Z',
  food: 'M11 9H9V2H7v7H5V2H3v7c0 2.12 1.66 3.84 3.75 3.97V22h2.5v-9.03C11.34 12.84 13 11.12 13 9V2h-2v7z M16 6v8h2.5v8H21V2c-2.76 0-5 2.24-5 4z',
  water: 'M12 2 C12 2 5 10.4 5 15 a7 7 0 0 0 14 0 C19 10.4 12 2 12 2 Z',
}

const imageId = (kind: WaypointKind) => `gpx-waypoint-${kind}`

/** A white tile with a dark glyph, or for any other waypoint a small dark dot. Drawn at twice the size, to stay sharp. */
function makeWaypointImage(kind: WaypointKind): ImageData {
  const side = kind === 'other' ? DOT_SIDE : TILE_SIDE
  const canvas = document.createElement('canvas')
  canvas.width = canvas.height = side * 2
  const ctx = canvas.getContext('2d')!
  ctx.scale(2, 2)
  if (kind === 'other') {
    for (const [radius, color] of [[side / 2, '#fff'], [side / 2 - 1.5, INK]] as const) {
      ctx.beginPath()
      ctx.arc(side / 2, side / 2, radius, 0, Math.PI * 2)
      ctx.fillStyle = color
      ctx.fill()
    }
  } else {
    ctx.beginPath()
    ctx.roundRect(0.5, 0.5, side - 1, side - 1, 4)
    ctx.fillStyle = '#fff'
    ctx.fill()
    ctx.strokeStyle = INK
    ctx.lineWidth = 1
    ctx.stroke()
    ctx.translate(4, 4)
    ctx.scale((side - 8) / 24, (side - 8) / 24)
    ctx.fillStyle = INK
    ctx.fill(new Path2D(GLYPHS[kind]), 'evenodd')
  }
  return ctx.getImageData(0, 0, canvas.width, canvas.height)
}

/** The popup's name and description, set as text: the file is whatever someone uploaded. */
function popupContent(waypoint: GpxWaypoint): HTMLElement {
  const box = document.createElement('div')
  Object.assign(box.style, {
    color: '#14181F', font: '600 14px/1.35 system-ui, sans-serif', paddingRight: '14px', whiteSpace: 'pre-line',
    overflowWrap: 'anywhere', maxHeight: '200px', overflowY: 'auto',
  })
  const { name, description } = waypoint
  const title = document.createElement('div')
  title.textContent = name ?? description ?? 'Waypoint'
  box.append(title)
  if (name && description && description !== name) {
    const text = document.createElement('div')
    text.style.fontWeight = '400'
    text.textContent = description
    box.append(text)
  }
  return box
}

/**
 * Draws a GPX file's waypoints: an icon for aid stations, food and water, a dot for anything else, above the route line
 * and under the runners' dots. Clicking one opens a popup with its name and description; clicking it again, or the map,
 * closes it. `clickable` off is for a map where a click already does something else.
 */
export function useWaypointLayer(
  mapRef: RefObject<MapLibreMap | null>,
  waypoints: GpxWaypoint[] | null,
  clickable = true,
) {
  useEffect(() => {
    const map = mapRef.current
    if (!map) return

    function apply() {
      const source = map!.getSource(SOURCE_ID) as GeoJSONSource | undefined
      if (!source && !waypoints?.length) return
      const data: GeoJSON.FeatureCollection<GeoJSON.Point> = {
        type: 'FeatureCollection',
        features: (waypoints ?? []).map(w => ({
          type: 'Feature',
          properties: { icon: imageId(w.kind), order: w.kind === 'other' ? 0 : 1 },
          geometry: { type: 'Point', coordinates: w.coordinate },
        })),
      }
      if (source) {
        source.setData(data)
        return
      }
      for (const kind of ['aid', 'food', 'water', 'other'] as const) {
        if (!map!.hasImage(imageId(kind))) map!.addImage(imageId(kind), makeWaypointImage(kind), { pixelRatio: 2 })
      }
      map!.addSource(SOURCE_ID, { type: 'geojson', data })
      map!.addLayer({
        id: WAYPOINT_LAYER_ID,
        type: 'symbol',
        source: SOURCE_ID,
        layout: {
          'icon-image': ['get', 'icon'],
          // Every waypoint shows, however close together; the plain dots go under the icons.
          'icon-allow-overlap': true,
          'icon-ignore-placement': true,
          'symbol-sort-key': ['get', 'order'],
        },
      })
    }

    // The same retry and style-switch handling as useRouteLayer, which explains it.
    function tryApply() {
      try {
        apply()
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
  }, [mapRef, waypoints])

  useEffect(() => {
    const map = mapRef.current
    if (!map || !clickable || !waypoints?.length) return
    const canvas = map.getCanvas()
    const popup = new Popup({ closeOnClick: false, focusAfterOpen: false, maxWidth: '260px' })
    let shown: GpxWaypoint | null = null
    popup.on('close', () => { shown = null })

    function waypointAt(event: MapMouseEvent): GpxWaypoint | null {
      // Runners' dots are elements over the map, and a click on one reaches the map too: it's theirs.
      if (event.originalEvent.target !== canvas) return null
      let nearest: GpxWaypoint | null = null
      let distance = CLICK_RADIUS
      for (const waypoint of waypoints!) {
        const d = map!.project(waypoint.coordinate).dist(event.point)
        if (d <= distance) {
          nearest = waypoint
          distance = d
        }
      }
      return nearest
    }

    function onClick(event: MapMouseEvent) {
      if (event.originalEvent.target !== canvas) return
      const waypoint = waypointAt(event)
      const wasShown = shown
      popup.remove()
      if (!waypoint || waypoint === wasShown) return
      popup
        .setLngLat(waypoint.coordinate)
        .setOffset((waypoint.kind === 'other' ? DOT_SIDE : TILE_SIDE) / 2 + 2)
        .setDOMContent(popupContent(waypoint))
        .addTo(map!)
      shown = waypoint
    }

    function onMouseMove(event: MapMouseEvent) {
      canvas.style.cursor = waypointAt(event) ? 'pointer' : ''
    }

    map.on('click', onClick)
    map.on('mousemove', onMouseMove)
    return () => {
      map.off('click', onClick)
      map.off('mousemove', onMouseMove)
      canvas.style.cursor = ''
      popup.remove()
    }
  }, [mapRef, waypoints, clickable])
}
