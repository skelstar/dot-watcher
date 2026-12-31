package nz.skelstar.dotwatcher.location

import java.time.Duration
import java.time.Instant

/**
 * Clock-aligned recording intervals (repo root README.md, "Position synchronisation"): instead
 * of "post every N seconds from whenever tracking started," snap to fixed wall-clock boundaries
 * (`:00`, `:15`, `:30`, `:45` for a 15s interval) so every runner's phone converges on the same
 * instants independently, without coordination — matching
 * ios/DotWatcher/DotWatcher/LocationManager.swift's `nextPostAt()`.
 */
fun nextPostAt(now: Instant, intervalSeconds: Long): Instant {
    val nowSeconds = now.epochSecond
    val nextEpochSecond = (Math.floorDiv(nowSeconds, intervalSeconds) + 1) * intervalSeconds
    return Instant.ofEpochSecond(nextEpochSecond)
}

/**
 * The `nextExpectedAt` to send with a position fixed at [fixedAt] and posted at [now]: the wait until the next post,
 * counted from the position's own time. Readers take the difference between the two as the wait, and a fix can be
 * several seconds old by the time it is posted (and is timed by GPS, not the phone's clock), so sending
 * [nextPostAt] itself would make the wait look longer than it is.
 */
fun nextExpectedAt(fixedAt: Instant, now: Instant, intervalSeconds: Long): Instant =
    fixedAt.plus(Duration.between(now, nextPostAt(now, intervalSeconds)))
