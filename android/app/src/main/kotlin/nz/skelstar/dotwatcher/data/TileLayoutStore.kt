package nz.skelstar.dotwatcher.data

import android.content.Context
import nz.skelstar.dotwatcher.ui.start.TileLayout
import nz.skelstar.dotwatcher.ui.start.TileLayoutCodec

/** The start screen's layout on this phone. It never leaves the phone and isn't sensitive, so plain
 *  SharedPreferences. Nothing saved, or something unreadable, means the starting layout. */
class TileLayoutStore(context: Context) {
    private val prefs = context.applicationContext.getSharedPreferences(PREFS_NAME, Context.MODE_PRIVATE)

    fun load(): TileLayout =
        prefs.getString(KEY_LAYOUT, null)?.let(TileLayoutCodec::decode) ?: TileLayout.Starting

    fun save(layout: TileLayout) {
        prefs.edit().putString(KEY_LAYOUT, TileLayoutCodec.encode(layout)).apply()
    }

    fun clear() {
        prefs.edit().clear().apply()
    }

    private companion object {
        const val PREFS_NAME = "dotwatcher_start_tiles"
        const val KEY_LAYOUT = "layout"
    }
}
