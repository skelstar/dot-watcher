package nz.skelstar.dotwatcher.ui.map

import android.graphics.PointF
import android.graphics.RectF
import android.view.HapticFeedbackConstants
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.padding
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.rememberUpdatedState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.key
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.layout.layout
import androidx.compose.foundation.gestures.detectDragGesturesAfterLongPress
import androidx.compose.ui.draw.drawBehind
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.LocalLifecycleOwner
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import androidx.compose.ui.viewinterop.AndroidView
import androidx.lifecycle.Lifecycle
import androidx.lifecycle.LifecycleEventObserver
import nz.skelstar.dotwatcher.location.nextPostAt
import nz.skelstar.dotwatcher.network.MapMessagePin
import nz.skelstar.dotwatcher.network.NearbyDot
import nz.skelstar.dotwatcher.network.RunnerPosition
import nz.skelstar.dotwatcher.route.RoutePoint
import nz.skelstar.dotwatcher.route.RouteWaypoint
import nz.skelstar.dotwatcher.route.WaypointKind
import nz.skelstar.dotwatcher.route.isDrawable
import org.maplibre.android.MapLibre
import org.maplibre.android.camera.CameraPosition
import org.maplibre.android.camera.CameraUpdateFactory
import org.maplibre.android.geometry.LatLng
import org.maplibre.android.geometry.LatLngBounds
import org.maplibre.android.maps.MapLibreMap
import org.maplibre.android.maps.MapView
import org.maplibre.android.maps.Style
import org.maplibre.android.style.expressions.Expression.get
import org.maplibre.android.style.layers.CircleLayer
import org.maplibre.android.style.layers.FillLayer
import org.maplibre.android.style.layers.LineLayer
import org.maplibre.android.style.layers.PropertyFactory.circleOpacity
import org.maplibre.android.style.layers.PropertyFactory.circleRadius
import org.maplibre.android.style.layers.PropertyFactory.circleStrokeColor
import org.maplibre.android.style.layers.PropertyFactory.circleStrokeWidth
import org.maplibre.android.style.layers.PropertyFactory.fillColor
import org.maplibre.android.style.layers.PropertyFactory.fillOpacity
import com.google.gson.JsonArray
import org.maplibre.android.style.layers.PropertyFactory.iconAllowOverlap
import org.maplibre.android.style.layers.PropertyFactory.iconAnchor
import org.maplibre.android.style.layers.PropertyFactory.iconOffset
import org.maplibre.android.style.layers.PropertyFactory.iconIgnorePlacement
import org.maplibre.android.style.layers.PropertyFactory.iconImage
import org.maplibre.android.style.layers.PropertyFactory.iconRotate
import org.maplibre.android.style.layers.PropertyFactory.iconRotationAlignment
import org.maplibre.android.style.layers.PropertyFactory.iconSize
import org.maplibre.android.style.layers.Property
import org.maplibre.android.style.layers.PropertyFactory.lineCap
import org.maplibre.android.style.layers.PropertyFactory.lineColor
import org.maplibre.android.style.layers.PropertyFactory.lineJoin
import org.maplibre.android.style.layers.PropertyFactory.lineOpacity
import org.maplibre.android.style.layers.PropertyFactory.lineWidth
import org.maplibre.android.style.layers.PropertyFactory.symbolSortKey
import org.maplibre.android.style.layers.SymbolLayer
import org.maplibre.android.style.sources.GeoJsonSource
import org.maplibre.geojson.Feature
import org.maplibre.geojson.FeatureCollection
import org.maplibre.geojson.LineString
import org.maplibre.geojson.Point
import org.maplibre.geojson.Polygon
import java.time.Duration
import java.time.Instant
import kotlin.math.abs
import kotlin.math.ceil
import kotlin.math.hypot
import kotlin.math.roundToInt

private const val RUNNERS_SOURCE_ID = "runners-source"
private const val RUNNERS_LAYER_ID = "runners-layer"
/** Degrees across the view when following starts, the same close view as iOS (`TrackingMapScreen`'s 0.01 span). */
private const val FOLLOW_SPAN = 0.01
private const val FOLLOW_SOURCE_ID = "follow-source"
private const val FOLLOW_LAYER_ID = "follow-layer"
private const val RUNNER_NAME_PROPERTY = "runnerName"
/** Fraction of the visible longitude span the camera may drift from what follow / fit-all aimed
 *  for (after a user gesture) before the app lets go — see the redesign's "Build note". */
private const val RELEASE_THRESHOLD = 0.1
private const val HEADING_PROPERTY = "heading"
private const val ICON_PROPERTY = "icon"
/** Race-number tags (RaceTags.kt): their own layer, each bitmap placed by its top-left corner from the dot. */
private const val RACE_TAGS_SOURCE_ID = "race-tags-source"
private const val RACE_TAGS_LAYER_ID = "race-tags-layer"
private const val OFFSET_PROPERTY = "offset"

private const val NEARBY_SOURCE_ID = "nearby-source"
private const val NEARBY_LAYER_ID = "nearby-layer"
private const val JOIN_RANGE_SOURCE_ID = "join-range-source"
private const val JOIN_RANGE_FILL_LAYER_ID = "join-range-fill-layer"
private const val NEARBY_IMAGE = "nearby-dot"
private const val NEARBY_LOCKED_IMAGE = "nearby-dot-locked"

private const val CHEVRONS_SOURCE_ID = "chevrons-source"
private const val CHEVRONS_LAYER_ID = "chevrons-layer"

private const val MESSAGE_PINS_SOURCE_ID = "message-pins-source"
private const val MESSAGE_PINS_LAYER_ID = "message-pins-layer"
/** One image per pin size, named for it, so a change of size in Settings picks up at once. */
private const val MESSAGE_PIN_IMAGE_PREFIX = "message-pin-"
private const val MESSAGE_PIN_ID_PROPERTY = "pinId"

private const val ROUTE_SOURCE_ID = "route-source"
private const val ROUTE_LAYER_ID = "route-line"
/** Strava orange, as on iOS (LinzMap.swift). */
private const val ROUTE_COLOR = "#FC4C02"

private const val WAYPOINTS_SOURCE_ID = "waypoints-source"
private const val WAYPOINTS_LAYER_ID = "waypoints-layer"
private const val ORDER_PROPERTY = "order"
/** How far from a waypoint, in dp, a tap still opens it, as on iOS. */
private const val WAYPOINT_TAP_RADIUS = 26f

/** Images drawn with a dot are named for the dot size too, so a change in Settings picks up at once. */
private fun chevronIconId(colorIndex: Int, size: MapDotSize) = "runner-chevron-$colorIndex-${size.name}"
private fun pinIconId(spec: PinSpec, size: MapDotSize) = "${spec.key}|${size.name}"
private fun nearbyIconId(locked: Boolean, size: MapDotSize) =
    "${if (locked) NEARBY_LOCKED_IMAGE else NEARBY_IMAGE}-${size.name}"

/** Grey dots are this much of a runner's dot, as on iOS; [nearbyBitmap] draws them at 80% of [pinBitmap]'s. */
private const val NEARBY_SCALE = 0.9f / 0.8f
private const val FOLLOW_RADIUS = 25f

/**
 * Live map for one session: LINZ topo basemap (matching client/'s style, see
 * client/src/map/mapStyle.ts) plus one marker per runner from [positions], with a heading chevron
 * when [RunnerPosition.heading] is present — mirroring the fallback rule in repo root README.md
 * ("client" section). Each runner is colored via
 * [RunnerColorPalette]; [currentUserName]'s own marker always gets
 * [RunnerColorPalette.CURRENT_USER_INDEX]'s color (blue), the way iOS highlights the local
 * user's own marker.
 *
 * Camera: while [followedRunner] is set the camera tracks that runner; otherwise, while [fitAll],
 * it frames everyone (re-framed on each poll and whenever [fitAllTick] changes). A drag that
 * leaves the camera more than 10% of the visible width from where it was aimed calls
 * [onUserMovedCamera]; zoom alone never does, since it doesn't move the centre. Tapping a runner's
 * marker calls [onRunnerTapped].
 *
 * Markers are initials circles (see RunnerPins.kt) with a heading chevron orbiting them. While
 * [sendIntervalSeconds] is set (this device is sharing), the local user's pin wears a ring that
 * empties toward the next clock-aligned position send — unless [ownPaused] (critical battery), when
 * it goes grey with a pause badge and no ring or chevron, since no send is coming.
 */
@Composable
fun MapScreen(
    positions: List<RunnerPosition>,
    linzApiKey: String,
    currentUserName: String,
    followedRunner: String? = null,
    fitAll: Boolean = true,
    fitAllTick: Int = 0,
    onRunnerTapped: (String) -> Unit = {},
    onUserMovedCamera: () -> Unit = {},
    sendIntervalSeconds: Long? = null,
    ownPaused: Boolean = false,
    /** Casual only: people who are not in the crew, drawn as anonymous grey dots under the runners. */
    nearby: List<NearbyDot> = emptyList(),
    /** Casual only: runners (by name) who are in a named session rather than out casually. */
    lockedRunners: Set<String> = emptySet(),
    /** Casual only: runners (by name) shown because they share a group with the viewer, not as crew: drawn faint. */
    faintRunners: Set<String> = emptySet(),
    /** The organiser of a nearby session: the range around the join location, drawn as a yellow spot. */
    joinRange: JoinRange? = null,
    /** Casual only: coded groups' join areas near the person, drawn like [joinRange]. */
    otherJoinRanges: List<JoinRange> = emptyList(),
    /** GPX routes, drawn as orange lines under everything else: the session's one route, or on the
     *  casual map this person's own and their crew's. Lines with fewer than two points are skipped. */
    routes: List<List<RoutePoint>> = emptyList(),
    /** The waypoints in those routes' GPX files, drawn as icons (WaypointIcon.kt) above the lines and under everyone.
     *  They share the message pins' cards: a tap calls [onMessagePinTapped] with the waypoint's id. */
    waypoints: List<RouteWaypoint> = emptyList(),
    /** A route to show whole, once per change of [routeFocusTick] (a just-added route). The caller
     *  stops following and fitting at the same time, so the next poll doesn't pull the camera back. */
    routeFocus: List<RoutePoint>? = null,
    routeFocusTick: Int = 0,
    /** Called with the map's centre each time the camera settles, whatever moved it: the crosshair's point
     *  when choosing a group's join location (see JoinLocationOnMap.kt). */
    onCenterChanged: ((latitude: Double, longitude: Double) -> Unit)? = null,
    /** Message pins (MessagePins.kt), drawn above the runners; tapping one calls [onMessagePinTapped]. */
    messagePins: List<MapMessagePin> = emptyList(),
    onMessagePinTapped: (String) -> Unit = {},
    /** Whether these are a group's pins, which are coloured by role rather than like their owners' dots. */
    pinsInGroup: Boolean = true,
    /** Pins and waypoints whose cards are open (MessagePins.kt's [PinMessageCard]), each drawn above it. */
    openPinIds: Set<String> = emptySet(),
    /** Tapping an open card, with its pin's or waypoint's id: the caller closes it. */
    onPinCardTapped: (String) -> Unit = {},
    /** An open card's trash can, shown only on the person's own pins. */
    onDeletePinTapped: (MapMessagePin) -> Unit = {},
    /** Called for a press and hold on the map, to drop a pin there; null when this map can't. */
    onLongPress: ((latitude: Double, longitude: Double) -> Unit)? = null,
) {
    val context = LocalContext.current
    val lifecycleOwner = LocalLifecycleOwner.current

    val mapView = remember {
        MapLibre.getInstance(context)
        MapView(context)
    }

    var style: Style? by remember { mutableStateOf<Style?>(null) }
    // The map, once ready: race-number tags are laid out by where runners are on screen.
    val mapRef = remember { arrayOfNulls<MapLibreMap>(1) }
    // Race-number tag bitmaps registered with the style, by key, so ones no longer drawn can be removed.
    val raceTagImages = remember { mutableMapOf<String, RaceTagBitmap>() }
    val camera = remember { CameraAim() }
    // Counts camera moves, so an open pin card follows its pin while the map is dragged or zoomed.
    var cameraTick by remember { mutableIntStateOf(0) }
    val density = context.resources.displayMetrics.density

    // 1 Hz clock: drives stale/disconnected transitions and the send-countdown ring.
    val now by rememberSecondClock()
    val currentOnRunnerTapped by rememberUpdatedState(onRunnerTapped)
    val currentOnUserMoved by rememberUpdatedState(onUserMovedCamera)
    val currentOnCenterChanged by rememberUpdatedState(onCenterChanged)
    val currentOnMessagePinTapped by rememberUpdatedState(onMessagePinTapped)
    val currentOnLongPress by rememberUpdatedState(onLongPress)
    val pinSize = MessagePinSizeSetting.get(context)
    val dotSize = MapDotSizeSetting.get(context)
    val currentPinSize by rememberUpdatedState(pinSize)
    // Crew sharing one file, or a file listing a point twice, still make one icon and one card.
    val shownWaypoints = remember(waypoints) { waypoints.distinctBy { it.id } }
    val currentWaypoints by rememberUpdatedState(shownWaypoints)
    // The route lines last sent to the map: `update` runs every second (the clock), and a long route
    // shouldn't be re-uploaded each time.
    val shownRoutes = remember { ShownRoutes() }

    // Aim the camera whenever the inputs change. Our own animations are REASON_API_ANIMATION, so
    // they never set [CameraAim.userGesture] and can't trip the release check below.
    LaunchedEffect(style, positions, followedRunner, fitAll, fitAllTick) {
        if (style == null) return@LaunchedEffect
        val followed = followedRunner?.let { name -> positions.firstOrNull { it.runnerName == name } }
        mapView.getMapAsync { map ->
            when {
                followed != null -> {
                    val target = LatLng(followed.latitude, followed.longitude)
                    camera.aimed = target
                    if (camera.zoomedInOn != followed.runnerName) {
                        // Starting to follow someone zooms in close on them once, as on iOS; after that only the
                        // centre moves, so a zoom the person chooses stays.
                        camera.zoomedInOn = followed.runnerName
                        val half = FOLLOW_SPAN / 2
                        val close = LatLngBounds.Builder()
                            .include(LatLng(target.latitude + half, target.longitude + half))
                            .include(LatLng(target.latitude - half, target.longitude - half))
                            .build()
                        runCatching { map.animateCamera(CameraUpdateFactory.newLatLngBounds(close, 0)) }
                    } else {
                        map.animateCamera(CameraUpdateFactory.newLatLng(target))
                    }
                }
                fitAll && positions.isNotEmpty() -> {
                    camera.aimed = positions.centre()
                    camera.zoomedInOn = null
                    fitToPositions(map, positions)
                }
                else -> {
                    camera.aimed = null
                    camera.zoomedInOn = null
                }
            }
        }
    }

    LaunchedEffect(style, routeFocusTick) {
        val focus = routeFocus?.takeIf { it.isDrawable() } ?: return@LaunchedEffect
        if (style == null || routeFocusTick == 0) return@LaunchedEffect
        mapView.getMapAsync { map ->
            camera.aimed = null
            val bounds = LatLngBounds.Builder()
            focus.forEach { bounds.include(LatLng(it.latitude, it.longitude)) }
            runCatching { map.animateCamera(CameraUpdateFactory.newLatLngBounds(bounds.build(), 64)) }
        }
    }

    DisposableEffect(lifecycleOwner) {
        val observer = LifecycleEventObserver { _, event ->
            when (event) {
                Lifecycle.Event.ON_START -> mapView.onStart()
                Lifecycle.Event.ON_RESUME -> mapView.onResume()
                Lifecycle.Event.ON_PAUSE -> mapView.onPause()
                Lifecycle.Event.ON_STOP -> mapView.onStop()
                Lifecycle.Event.ON_DESTROY -> mapView.onDestroy()
                else -> Unit
            }
        }
        lifecycleOwner.lifecycle.addObserver(observer)
        onDispose {
            lifecycleOwner.lifecycle.removeObserver(observer)
        }
    }

    Box(modifier = Modifier.fillMaxSize()) {
        AndroidView(
            factory = {
                mapView.apply {
                    getMapAsync { map ->
                        mapRef[0] = map
                        // North stays up, as on iOS (LinzMap.swift): no two-finger rotation, so MapLibre's
                        // compass never appears. It sat top-right, under the button rail.
                        map.uiSettings.isRotateGesturesEnabled = false
                        map.uiSettings.isCompassEnabled = false
                        map.addOnCameraMoveStartedListener { reason ->
                            if (reason == MapLibreMap.OnCameraMoveStartedListener.REASON_API_GESTURE) {
                                camera.userGesture = true
                            }
                        }
                        map.addOnCameraMoveListener { cameraTick++ }
                        map.addOnCameraIdleListener {
                            cameraTick++
                            map.cameraPosition.target?.let { centre ->
                                currentOnCenterChanged?.invoke(centre.latitude, centre.longitude)
                            }
                            if (!camera.userGesture) return@addOnCameraIdleListener
                            camera.userGesture = false
                            val aimed = camera.aimed ?: return@addOnCameraIdleListener
                            val centre = map.cameraPosition.target ?: return@addOnCameraIdleListener
                            val span = map.projection.visibleRegion.latLngBounds.longitudeSpan
                            val limit = RELEASE_THRESHOLD * span
                            if (abs(centre.longitude - aimed.longitude) > limit ||
                                abs(centre.latitude - aimed.latitude) > limit
                            ) {
                                currentOnUserMoved()
                            }
                        }
                        map.addOnMapClickListener { latLng ->
                            val point: PointF = map.projection.toScreenLocation(latLng)
                            val slop = 28f // finger-sized hit area around the tap
                            // A pin wins over a dot beside it. Its head sits above its tip, so look further down.
                            val pinId = map.queryRenderedFeatures(
                                RectF(point.x - slop, point.y - slop, point.x + slop, point.y + slop + 16 * density * currentPinSize.scale),
                                MESSAGE_PINS_LAYER_ID,
                            ).firstOrNull()?.getStringProperty(MESSAGE_PIN_ID_PROPERTY)
                            if (pinId != null) {
                                currentOnMessagePinTapped(pinId)
                                return@addOnMapClickListener true
                            }
                            val hit = map.queryRenderedFeatures(
                                RectF(point.x - slop, point.y - slop, point.x + slop, point.y + slop),
                                RUNNERS_LAYER_ID, RACE_TAGS_LAYER_ID,
                            ).firstOrNull()?.getStringProperty(RUNNER_NAME_PROPERTY)
                            if (hit != null) {
                                currentOnRunnerTapped(hit)
                                return@addOnMapClickListener true
                            }
                            // Then the nearest waypoint within a finger's reach: a runner over one gets the tap.
                            val waypointId = currentWaypoints
                                .map { waypoint ->
                                    val spot = map.projection.toScreenLocation(waypoint.point.toLatLng())
                                    waypoint.id to hypot(spot.x - point.x, spot.y - point.y)
                                }
                                .filter { (_, distance) -> distance <= WAYPOINT_TAP_RADIUS * density }
                                .minByOrNull { (_, distance) -> distance }
                                ?.first
                            if (waypointId != null) currentOnMessagePinTapped(waypointId)
                            waypointId != null
                        }
                        map.addOnMapLongClickListener { latLng ->
                            val drop = currentOnLongPress ?: return@addOnMapLongClickListener false
                            performHapticFeedback(HapticFeedbackConstants.LONG_PRESS)
                            drop(latLng.latitude, latLng.longitude)
                            true
                        }
                        val styleUrl = "https://basemaps.linz.govt.nz/v1/styles/topographic-v2.json?api=$linzApiKey"
                        map.setStyle(styleUrl) { loadedStyle ->
                            loadedStyle.addSource(GeoJsonSource(CHEVRONS_SOURCE_ID))
                            loadedStyle.addLayer(
                                SymbolLayer(CHEVRONS_LAYER_ID, CHEVRONS_SOURCE_ID).withProperties(
                                    iconImage(get(ICON_PROPERTY)),
                                    iconRotate(get(HEADING_PROPERTY)),
                                    iconRotationAlignment("map"),
                                    iconAllowOverlap(true),
                                    iconIgnorePlacement(true),
                                )
                            )
                            loadedStyle.addSource(GeoJsonSource(ROUTE_SOURCE_ID))
                            loadedStyle.addLayerBelow(
                                LineLayer(ROUTE_LAYER_ID, ROUTE_SOURCE_ID).withProperties(
                                    lineColor(ROUTE_COLOR),
                                    lineOpacity(0.9f),
                                    lineWidth(5f),
                                    lineCap(Property.LINE_CAP_ROUND),
                                    lineJoin(Property.LINE_JOIN_ROUND),
                                ),
                                CHEVRONS_LAYER_ID,
                            )
                            shownRoutes.lines = null
                            // Added after the route line and under the chevrons, so above the one and below everyone.
                            loadedStyle.addSource(GeoJsonSource(WAYPOINTS_SOURCE_ID))
                            loadedStyle.addLayerBelow(
                                SymbolLayer(WAYPOINTS_LAYER_ID, WAYPOINTS_SOURCE_ID).withProperties(
                                    iconImage(get(ICON_PROPERTY)),
                                    // Every waypoint shows, however close together; "other" goes under the rest.
                                    iconAllowOverlap(true),
                                    iconIgnorePlacement(true),
                                    symbolSortKey(get(ORDER_PROPERTY)),
                                ),
                                CHEVRONS_LAYER_ID,
                            )
                            shownRoutes.waypoints = null
                            loadedStyle.addSource(GeoJsonSource(NEARBY_SOURCE_ID))
                            loadedStyle.addLayer(
                                SymbolLayer(NEARBY_LAYER_ID, NEARBY_SOURCE_ID).withProperties(
                                    iconImage(get(ICON_PROPERTY)),
                                    iconAllowOverlap(true),
                                    iconIgnorePlacement(true),
                                )
                            )
                            loadedStyle.addSource(GeoJsonSource(JOIN_RANGE_SOURCE_ID))
                            loadedStyle.addLayerBelow(
                                FillLayer(JOIN_RANGE_FILL_LAYER_ID, JOIN_RANGE_SOURCE_ID).withProperties(
                                    // A see-through yellow spot with no outline, matching the phone simulator.
                                    fillColor("#facc15"),
                                    fillOpacity(0.3f),
                                ),
                                // Under the waypoints, so it doesn't tint their white tiles.
                                WAYPOINTS_LAYER_ID,
                            )
                            loadedStyle.addSource(GeoJsonSource(RUNNERS_SOURCE_ID))
                            loadedStyle.addLayer(
                                SymbolLayer(RUNNERS_LAYER_ID, RUNNERS_SOURCE_ID).withProperties(
                                    iconImage(get(ICON_PROPERTY)),
                                    iconAllowOverlap(true),
                                    iconIgnorePlacement(true),
                                )
                            )
                            loadedStyle.addSource(GeoJsonSource(RACE_TAGS_SOURCE_ID))
                            loadedStyle.addLayer(
                                SymbolLayer(RACE_TAGS_LAYER_ID, RACE_TAGS_SOURCE_ID).withProperties(
                                    iconImage(get(ICON_PROPERTY)),
                                    iconAnchor(Property.ICON_ANCHOR_TOP_LEFT),
                                    iconOffset(get(OFFSET_PROPERTY)),
                                    iconAllowOverlap(true),
                                    iconIgnorePlacement(true),
                                )
                            )
                            loadedStyle.addSource(GeoJsonSource(FOLLOW_SOURCE_ID))
                            loadedStyle.addLayerBelow(
                                CircleLayer(FOLLOW_LAYER_ID, FOLLOW_SOURCE_ID).withProperties(
                                    circleRadius(FOLLOW_RADIUS),
                                    circleOpacity(0f),
                                    circleStrokeColor("#0A84FF"),
                                    circleStrokeWidth(3f),
                                ),
                                RUNNERS_LAYER_ID,
                            )
                            // Added last, so pins draw above the runners.
                            loadedStyle.addSource(GeoJsonSource(MESSAGE_PINS_SOURCE_ID))
                            loadedStyle.addLayer(
                                SymbolLayer(MESSAGE_PINS_LAYER_ID, MESSAGE_PINS_SOURCE_ID).withProperties(
                                    iconImage(get(ICON_PROPERTY)),
                                    iconAnchor(Property.ICON_ANCHOR_BOTTOM),
                                    iconAllowOverlap(true),
                                    iconIgnorePlacement(true),
                                )
                            )
                            style = loadedStyle
                        }
                    }
                }
            },
            modifier = Modifier.fillMaxSize(),
            update = { view ->
                val currentStyle = style ?: return@AndroidView
                val source = currentStyle.getSourceAs<GeoJsonSource>(RUNNERS_SOURCE_ID) ?: return@AndroidView
                val ringStep = sendIntervalSeconds?.let { interval ->
                    val remainingMs = Duration.between(now, nextPostAt(now, interval)).toMillis()
                    ceil(RING_STEPS * remainingMs / (interval * 1000.0)).toInt().coerceIn(0, RING_STEPS)
                }
                val allSpecs = positions.associate {
                    it.runnerName to pinSpecFor(it, currentUserName, now, ringStep, ownPaused, it.runnerName in lockedRunners, it.runnerName in faintRunners)
                }
                // Runners in a group shown by number are drawn as race-number tags on their own layer, not pins.
                val (tagged, plain) = positions.partition { !it.raceNumber.isNullOrBlank() }
                val specs = allSpecs.filterKeys { name -> plain.any { it.runnerName == name } }
                updateRaceTags(currentStyle, mapRef[0], tagged, allSpecs, currentUserName, density, dotSize.tagScale, raceTagImages)
                // Dot images are drawn as they are first needed, at the chosen size.
                val dotDensity = density * dotSize.scale
                specs.values.distinctBy { it.key }.forEach { spec ->
                    val image = pinIconId(spec, dotSize)
                    if (currentStyle.getImage(image) == null) {
                        currentStyle.addImage(image, pinBitmap(spec, dotDensity))
                    }
                    val chevron = chevronIconId(spec.colorIndex, dotSize)
                    if (currentStyle.getImage(chevron) == null) {
                        val color = RunnerColorPalette.colorAt(spec.colorIndex)
                        currentStyle.addImage(chevron, chevronBitmap(color, dotDensity))
                    }
                }
                nearby.map { it.inSession }.distinct().forEach { locked ->
                    val image = nearbyIconId(locked, dotSize)
                    if (currentStyle.getImage(image) == null) {
                        currentStyle.addImage(image, nearbyBitmap(locked, dotDensity * NEARBY_SCALE))
                    }
                }
                currentStyle.getLayer(FOLLOW_LAYER_ID)?.setProperties(circleRadius(FOLLOW_RADIUS * dotSize.scale))
                source.setGeoJson(plain.toPinFeatures(specs, dotSize))
                currentStyle.getSourceAs<GeoJsonSource>(NEARBY_SOURCE_ID)?.setGeoJson(nearby.toNearbyFeatures(dotSize))
                messagePins.map { messagePinColor(it, pinsInGroup) }.distinct().forEach { color ->
                    val image = messagePinImageId(pinSize, color)
                    if (currentStyle.getImage(image) == null) {
                        currentStyle.addImage(image, messagePinBitmap(density * pinSize.scale, color))
                    }
                }
                currentStyle.getSourceAs<GeoJsonSource>(MESSAGE_PINS_SOURCE_ID)
                    ?.setGeoJson(messagePins.toMessagePinFeatures(pinSize, pinsInGroup))
                val drawable = routes.filter { it.isDrawable() }
                if (shownRoutes.lines != drawable) {
                    currentStyle.getSourceAs<GeoJsonSource>(ROUTE_SOURCE_ID)?.let { routeSource ->
                        routeSource.setGeoJson(drawable.toRouteFeatures())
                        shownRoutes.lines = drawable
                    }
                }
                if (shownRoutes.waypoints != shownWaypoints || shownRoutes.waypointSize != pinSize) {
                    currentStyle.getSourceAs<GeoJsonSource>(WAYPOINTS_SOURCE_ID)?.let { waypointSource ->
                        shownWaypoints.map { it.kind }.distinct().forEach { kind ->
                            val image = waypointImageId(kind, pinSize)
                            if (currentStyle.getImage(image) == null) {
                                currentStyle.addImage(image, waypointBitmap(kind, density * pinSize.scale))
                            }
                        }
                        waypointSource.setGeoJson(shownWaypoints.toWaypointFeatures(pinSize))
                        shownRoutes.waypoints = shownWaypoints
                        shownRoutes.waypointSize = pinSize
                    }
                }
                val joinRangeSource = currentStyle.getSourceAs<GeoJsonSource>(JOIN_RANGE_SOURCE_ID)
                val spots = listOfNotNull(joinRange) + otherJoinRanges
                joinRangeSource?.setGeoJson(FeatureCollection.fromFeatures(spots.map { Feature.fromGeometry(it.toPolygon()) }))
                currentStyle.getSourceAs<GeoJsonSource>(CHEVRONS_SOURCE_ID)
                    ?.setGeoJson(plain.toChevronFeatures(specs, dotSize))

                val followedPosition = followedRunner?.let { name -> positions.firstOrNull { it.runnerName == name } }
                val followSource = currentStyle.getSourceAs<GeoJsonSource>(FOLLOW_SOURCE_ID)
                if (followedPosition != null) {
                    followSource?.setGeoJson(
                        Feature.fromGeometry(Point.fromLngLat(followedPosition.longitude, followedPosition.latitude))
                    )
                } else {
                    followSource?.setGeoJson(FeatureCollection.fromFeatures(emptyList<Feature>()))
                }
            },
        )

        val map = mapRef[0]
        // Waypoints' cards first, so a message pin's card is on top of them.
        val openCards = if (map != null && style != null) {
            shownWaypoints.filter { it.id in openPinIds }.map { waypoint ->
                OpenCard(
                    id = waypoint.id,
                    spot = waypoint.point.toLatLng(),
                    text = waypoint.cardText,
                    lift = waypointCardLift(pinSize),
                    lineStart = 0.dp,
                    onDelete = null,
                )
            } + messagePins.filter { it.id in openPinIds }.map { pin ->
                OpenCard(
                    id = pin.id,
                    spot = LatLng(pin.latitude, pin.longitude),
                    text = pin.signedMessage(),
                    lift = pinCardLift(pinSize),
                    lineStart = pinHeadCentre(pinSize),
                    onDelete = if (pin.isMine) ({ onDeletePinTapped(pin) }) else null,
                )
            }
        } else {
            emptyList()
        }
        for (openCard in openCards) {
            key(openCard.id) {
                val spot = remember(cameraTick, openCard.spot) { map!!.projection.toScreenLocation(openCard.spot) }
                val lift = openCard.lift
                val lineStart = openCard.lineStart
                // Where the card was left (dp, from just above the pin), and the finger's movement while dragging (px).
                val saved = PinCards.offset(context, openCard.id)
                var dragged by remember { mutableStateOf(Offset.Zero) }
                // The card's size from its last layout, for the line's end.
                val cardSize = remember { CardSize() }
                fun letGo() {
                    val moved = PinCards.offset(context, openCard.id) + dragged / density
                    dragged = Offset.Zero
                    PinCards.move(context, openCard.id, moved)
                }
                PinMessageCard(
                    text = openCard.text,
                    onClose = { onPinCardTapped(openCard.id) },
                    onDelete = openCard.onDelete,
                    modifier = Modifier
                        // A moved card: a thin line from the pin's head (or the waypoint) to the card's nearest edge.
                        .drawBehind {
                            val dx = saved.x.dp.toPx() + dragged.x
                            val dy = saved.y.dp.toPx() + dragged.y
                            if (dx == 0f && dy == 0f) return@drawBehind
                            val left = spot.x - cardSize.width / 2f + dx
                            val top = spot.y - lift.toPx() - cardSize.height + dy
                            val head = Offset(spot.x, spot.y - lineStart.toPx())
                            val end = Offset(
                                head.x.coerceIn(left, left + cardSize.width),
                                head.y.coerceIn(top, top + cardSize.height),
                            )
                            drawLine(PIN_CARD_LINE_COLOR, head, end, strokeWidth = 1.dp.toPx())
                        }
                        // Centred over the pin with its bottom edge just above it, then moved.
                        .layout { measurable, constraints ->
                            val card = measurable.measure(constraints.copy(minWidth = 0, minHeight = 0))
                            cardSize.width = card.width
                            cardSize.height = card.height
                            layout(constraints.maxWidth, constraints.maxHeight) {
                                card.place(
                                    (spot.x - card.width / 2f + saved.x.dp.toPx() + dragged.x).roundToInt(),
                                    (spot.y - lift.toPx() - card.height + saved.y.dp.toPx() + dragged.y).roundToInt(),
                                )
                            }
                        }
                        // Press and hold, then drag; let go and it stays (or goes back, if let go near its usual place).
                        .pointerInput(openCard.id) {
                            detectDragGesturesAfterLongPress(
                                onDragStart = { mapView.performHapticFeedback(HapticFeedbackConstants.LONG_PRESS) },
                                onDrag = { change, amount ->
                                    change.consume()
                                    dragged += amount
                                },
                                onDragEnd = { letGo() },
                                onDragCancel = { letGo() },
                            )
                        },
                )
            }
        }

        if (positions.isEmpty()) {
            Text(
                text = "Waiting for the first position…",
                modifier = Modifier
                    .align(Alignment.TopCenter)
                    .padding(top = 16.dp),
                style = MaterialTheme.typography.bodyMedium,
            )
        }
    }
}

/** A nearby session's range: [radiusMeters] around the join location. */
data class JoinRange(val latitude: Double, val longitude: Double, val radiusMeters: Int)

private const val JOIN_RANGE_POINTS = 72
private const val METRES_PER_DEGREE_LATITUDE = 111_320.0

/** The range as a polygon of [JOIN_RANGE_POINTS] points (flat-earth is plenty at 500 m). */
internal fun JoinRange.toPolygon(): Polygon {
    val dLat = radiusMeters / METRES_PER_DEGREE_LATITUDE
    val dLon = dLat / kotlin.math.cos(Math.toRadians(latitude))
    val ring = (0..JOIN_RANGE_POINTS).map { i ->
        val angle = 2 * Math.PI * (i % JOIN_RANGE_POINTS) / JOIN_RANGE_POINTS
        Point.fromLngLat(longitude + dLon * kotlin.math.cos(angle), latitude + dLat * kotlin.math.sin(angle))
    }
    return Polygon.fromLngLats(listOf(ring))
}

/** A card's size from its last layout, for drawing its line: not Compose state, as layout comes before drawing. */
private class CardSize(var width: Int = 0, var height: Int = 0)

/** One open card: a message pin's or a waypoint's. [lift] is how far its bottom edge sits above [spot], and
 *  [lineStart] how far above it a moved card's line starts. */
private class OpenCard(
    val id: String,
    val spot: LatLng,
    val text: String,
    val lift: Dp,
    val lineStart: Dp,
    val onDelete: (() -> Unit)?,
)

/** Not Compose state: only read and written inside the map's `update`. Null until a style has had
 *  its route and waypoint sources filled. */
private class ShownRoutes(
    var lines: List<List<RoutePoint>>? = null,
    var waypoints: List<RouteWaypoint>? = null,
    var waypointSize: MessagePinSize? = null,
)

private fun RoutePoint.toLatLng() = LatLng(latitude, longitude)

private fun List<RouteWaypoint>.toWaypointFeatures(size: MessagePinSize): FeatureCollection =
    FeatureCollection.fromFeatures(
        map { waypoint ->
            Feature.fromGeometry(Point.fromLngLat(waypoint.point.longitude, waypoint.point.latitude)).apply {
                addStringProperty(ICON_PROPERTY, waypointImageId(waypoint.kind, size))
                addNumberProperty(ORDER_PROPERTY, if (waypoint.kind == WaypointKind.OTHER) 0 else 1)
            }
        }
    )

private fun List<List<RoutePoint>>.toRouteFeatures(): FeatureCollection =
    FeatureCollection.fromFeatures(
        map { line ->
            Feature.fromGeometry(LineString.fromLngLats(line.map { Point.fromLngLat(it.longitude, it.latitude) }))
        }
    )

/** Mutable camera bookkeeping shared between the effect that aims the camera and the listeners that
 *  decide whether the user has since pulled it away. Not Compose state: it is only read from map
 *  callbacks, never during composition. */
/** [zoomedInOn] is who the camera last zoomed in on when following started; null once nobody is followed, so
 *  following again zooms in again. */
private class CameraAim(
    var aimed: LatLng? = null,
    var userGesture: Boolean = false,
    var zoomedInOn: String? = null,
)

private fun messagePinImageId(size: MessagePinSize, color: Int) = "$MESSAGE_PIN_IMAGE_PREFIX${size.name}-$color"

private fun List<MapMessagePin>.toMessagePinFeatures(size: MessagePinSize, inGroup: Boolean): FeatureCollection =
    FeatureCollection.fromFeatures(
        map { pin ->
            Feature.fromGeometry(Point.fromLngLat(pin.longitude, pin.latitude)).apply {
                addStringProperty(MESSAGE_PIN_ID_PROPERTY, pin.id)
                addStringProperty(ICON_PROPERTY, messagePinImageId(size, messagePinColor(pin, inGroup)))
            }
        }
    )

private fun List<NearbyDot>.toNearbyFeatures(size: MapDotSize): FeatureCollection =
    FeatureCollection.fromFeatures(
        map { dot ->
            Feature.fromGeometry(Point.fromLngLat(dot.longitude, dot.latitude)).apply {
                addStringProperty(ICON_PROPERTY, nearbyIconId(dot.inSession, size))
            }
        }
    )

private fun List<RunnerPosition>.centre(): LatLng {
    val lat = (minOf { it.latitude } + maxOf { it.latitude }) / 2
    val lng = (minOf { it.longitude } + maxOf { it.longitude }) / 2
    return LatLng(lat, lng)
}

/**
 * Draws [tagged] runners as race-number tags (RaceTags.kt): each tag's place comes from where the runners are on
 * screen, so close ones group. Bitmaps are registered as needed and removed once no tag uses them. Before the map is
 * ready every tag sits beside its dot.
 */
private fun updateRaceTags(
    style: Style,
    map: MapLibreMap?,
    tagged: List<RunnerPosition>,
    specs: Map<String, PinSpec>,
    currentUserName: String,
    density: Float,
    scale: Float,
    images: MutableMap<String, RaceTagBitmap>,
) {
    val source = style.getSourceAs<GeoJsonSource>(RACE_TAGS_SOURCE_ID) ?: return
    val offsets = map?.let { m ->
        RaceTagLayout.offsets(
            tagged.associate { position ->
                val point = m.projection.toScreenLocation(LatLng(position.latitude, position.longitude))
                position.runnerName to ScreenPoint(point.x / (density * scale), point.y / (density * scale))
            }
        )
    }.orEmpty()
    val used = mutableSetOf<String>()
    val features = tagged.map { position ->
        val offset = offsets[position.runnerName] ?: RaceTagLayout.ALONE
        val isMe = position.runnerName == currentUserName
        val spec = RaceTagSpec(
            number = position.raceNumber.orEmpty(),
            colorIndex = if (isMe) RunnerColorPalette.CURRENT_USER_INDEX else RunnerColorPalette.indexForName(position.runnerName),
            offsetX = wholeDp(offset.x),
            offsetY = wholeDp(offset.y),
            stale = specs[position.runnerName]?.state?.let { it != PinState.Live } ?: false,
            scale = scale,
        )
        val drawn = images.getOrPut(spec.key) {
            raceTagBitmap(spec, density * scale).also { style.addImage(spec.key, it.bitmap) }
        }
        used += spec.key
        Feature.fromGeometry(Point.fromLngLat(position.longitude, position.latitude)).apply {
            addStringProperty(RUNNER_NAME_PROPERTY, position.runnerName)
            addStringProperty(ICON_PROPERTY, spec.key)
            addProperty(OFFSET_PROPERTY, JsonArray().apply {
                add(drawn.leftDp * scale)
                add(drawn.topDp * scale)
            })
        }
    }
    source.setGeoJson(FeatureCollection.fromFeatures(features))
    (images.keys - used).forEach { key ->
        style.removeImage(key)
        images.remove(key)
    }
}

private fun List<RunnerPosition>.toPinFeatures(specs: Map<String, PinSpec>, size: MapDotSize): FeatureCollection =
    FeatureCollection.fromFeatures(
        mapNotNull { position ->
            val spec = specs[position.runnerName] ?: return@mapNotNull null
            Feature.fromGeometry(Point.fromLngLat(position.longitude, position.latitude)).apply {
                addStringProperty(RUNNER_NAME_PROPERTY, position.runnerName)
                addStringProperty(ICON_PROPERTY, pinIconId(spec, size))
            }
        }
    )

/** Chevrons only for runners who are moving and reporting: iOS drops the chevron for stale and
 *  disconnected runners, since a heading from a position that old is misleading. */
private fun List<RunnerPosition>.toChevronFeatures(specs: Map<String, PinSpec>, size: MapDotSize): FeatureCollection =
    FeatureCollection.fromFeatures(
        mapNotNull { position ->
            val spec = specs[position.runnerName] ?: return@mapNotNull null
            val heading = position.heading ?: return@mapNotNull null
            if (spec.state != PinState.Live || spec.paused) return@mapNotNull null
            Feature.fromGeometry(Point.fromLngLat(position.longitude, position.latitude)).apply {
                addNumberProperty(HEADING_PROPERTY, heading)
                addStringProperty(ICON_PROPERTY, chevronIconId(spec.colorIndex, size))
            }
        }
    )

private fun fitToPositions(map: MapLibreMap, positions: List<RunnerPosition>) {
    if (positions.size == 1) {
        val only = positions.first()
        map.animateCamera(
            CameraUpdateFactory.newCameraPosition(
                CameraPosition.Builder()
                    .target(LatLng(only.latitude, only.longitude))
                    .zoom(15.0)
                    .build()
            )
        )
        return
    }

    val boundsBuilder = LatLngBounds.Builder()
    positions.forEach { boundsBuilder.include(LatLng(it.latitude, it.longitude)) }
    runCatching {
        map.animateCamera(CameraUpdateFactory.newLatLngBounds(boundsBuilder.build(), 96))
    }
}
