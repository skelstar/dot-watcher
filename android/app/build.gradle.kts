import java.util.Properties

plugins {
    alias(libs.plugins.android.application)
    alias(libs.plugins.kotlin.android)
    alias(libs.plugins.kotlin.compose)
    alias(libs.plugins.kotlin.serialization)
}

// Secrets that shouldn't be committed (LINZ API key) live in local.properties, the same
// gitignored, per-checkout file Android already uses for the SDK path. See README.md for
// how to obtain a key; client/.env.example follows the equivalent convention for the web
// client's VITE_LINZ_API_KEY.
val localProperties = Properties().apply {
    val file = rootProject.file("local.properties")
    if (file.exists()) {
        file.inputStream().use { load(it) }
    }
}
val linzApiKey: String = localProperties.getProperty("LINZ_API_KEY", "")
// LAN address of the dev server, for the "device" build type below — a real phone can't resolve
// 10.0.2.2 (that's the emulator's own loopback alias) or a .local mDNS hostname the way iOS's
// jakkuu.local (project.pbxproj's Device config) can, so this is a plain LAN IP instead. Falls
// back to a value that fails obviously (unresolvable host) rather than silently pointing at
// nothing, if a developer forgets to set it.
val deviceApiBaseUrl: String = localProperties.getProperty("DEVICE_API_BASE_URL", "http://192.0.2.0:8080")

// Release signing — absent for any developer who hasn't set these up (e.g. CI, or a fresh
// checkout), in which case the release build type below falls back to unsigned rather than
// failing the build; only an actual Play Store upload needs a signed bundle. See
// local.properties.example for how to generate the keystore.
val releaseStoreFile: String? = localProperties.getProperty("RELEASE_STORE_FILE")?.ifBlank { null }
val releaseStorePassword: String? = localProperties.getProperty("RELEASE_STORE_PASSWORD")?.ifBlank { null }
val releaseKeyAlias: String? = localProperties.getProperty("RELEASE_KEY_ALIAS")?.ifBlank { null }
val releaseKeyPassword: String? = localProperties.getProperty("RELEASE_KEY_PASSWORD")?.ifBlank { null }

// Version code = the number of commits in the history being built (`git rev-list --count HEAD`),
// the same scheme as the iOS build number, so it never needs bumping by hand. Play refuses any
// upload whose version code isn't higher than every earlier one, on any track, so a branch with
// more commits than staging can block staging's next upload until it's merged; see
// docs/android-play-internal.html. `-PappVersionCode=N` overrides it (the Play upload workflow
// passes the count it worked out itself). Without git, or in a shallow clone (CI's debug build),
// the count is meaningless; that's fine for builds that are never uploaded, and Play would refuse
// the low number anyway.
val appVersionCode: Int = (findProperty("appVersionCode") as String?)?.trim()?.toIntOrNull()
    ?: runCatching {
        providers.exec {
            commandLine("git", "rev-list", "--count", "HEAD")
            workingDir = rootProject.projectDir
        }.standardOutput.asText.get().trim().toInt()
    }.getOrElse {
        logger.warn("DotWatcher: couldn't count git commits for versionCode; using 1")
        1
    }
// Version name: bump projectVersionName in a normal PR when starting a new version, like
// MARKETING_VERSION in the Xcode project. `-PappVersionName=1.4.4` overrides it for one build (the
// workflow's typed version). The Play upload workflow reads the quoted value on this line, so keep
// it a plain literal.
val projectVersionName = "1.6.0"
val appVersionName: String = (findProperty("appVersionName") as String?)?.trim()?.ifBlank { null }
    ?: projectVersionName

android {
    namespace = "nz.skelstar.dotwatcher"
    compileSdk = 36

    defaultConfig {
        applicationId = "nz.skelstar.dotwatcher"
        minSdk = 26
        targetSdk = 36
        versionCode = appVersionCode
        versionName = appVersionName

        buildConfigField("String", "LINZ_API_KEY", "\"$linzApiKey\"")
        // Used only to build the "join my session" share link (WEB_BASE_URL + "/code/" +
        // inviteCode) — always the production web app, even for debug/device builds, since a
        // shared invite link needs to work for whoever receives it, not just the sender's local
        // dev setup. Matches DOTWATCHER_WEB_BASE_URL's Release value in
        // ios/DotWatcher/DotWatcher.xcodeproj/project.pbxproj.
        buildConfigField("String", "WEB_BASE_URL", "\"https://dot-watcher.skelstar.io\"")
    }

    signingConfigs {
        if (releaseStoreFile != null && releaseStorePassword != null && releaseKeyAlias != null && releaseKeyPassword != null) {
            create("release") {
                storeFile = file(releaseStoreFile)
                storePassword = releaseStorePassword
                keyAlias = releaseKeyAlias
                keyPassword = releaseKeyPassword
            }
        }
    }

    // Three build types, matching iOS's Debug/Device/Release split
    // (ios/DotWatcher/DotWatcher.xcodeproj/project.pbxproj) — which target to use depends on
    // where the dev server you're testing against is reachable from:
    //   debug   - emulator, dev server on this same machine
    //   device  - real phone (USB or Wi-Fi), dev server on this machine's LAN
    //   release - any device, production server
    buildTypes {
        // Points at the Android emulator's host-loopback alias for the local dev server
        // (see docker-compose.yml / server/README.md for running it locally; launchSettings.json
        // fixes the port at 8080). Only reachable from the emulator, not a real device — see
        // "device" below for that case.
        debug {
            buildConfigField("String", "API_BASE_URL", "\"http://10.0.2.2:8080\"")
        }
        // For running on a real, physically connected phone against a dev server on your LAN.
        // Requires DEVICE_API_BASE_URL in local.properties (see local.properties.example) set to
        // this machine's LAN IP, e.g. "http://192.168.1.23:8080" — found via `ipconfig getifaddr
        // en0` on macOS. Phone and dev machine must be on the same Wi-Fi network.
        create("device") {
            initWith(getByName("debug"))
            buildConfigField("String", "API_BASE_URL", "\"$deviceApiBaseUrl\"")
        }
        release {
            isMinifyEnabled = false
            // Matches DOTWATCHER_API_BASE_URL in ios/DotWatcher/DotWatcher.xcodeproj/project.pbxproj's
            // Release configuration.
            buildConfigField("String", "API_BASE_URL", "\"https://dot-watcher.skelstar.io/api\"")
            proguardFiles(
                getDefaultProguardFile("proguard-android-optimize.txt"),
                "proguard-rules.pro"
            )
            signingConfigs.findByName("release")?.let { signingConfig = it }
        }
    }

    buildFeatures {
        compose = true
        buildConfig = true
    }

    compileOptions {
        sourceCompatibility = JavaVersion.VERSION_17
        targetCompatibility = JavaVersion.VERSION_17
    }

    kotlinOptions {
        jvmTarget = "17"
    }
}

dependencies {
    implementation(libs.androidx.core.ktx)
    implementation(libs.androidx.lifecycle.runtime.ktx)
    implementation(libs.androidx.lifecycle.runtime.compose)
    implementation(libs.androidx.lifecycle.viewmodel.ktx)
    implementation(libs.androidx.lifecycle.viewmodel.compose)
    implementation(libs.androidx.activity.compose)
    implementation(platform(libs.androidx.compose.bom))
    implementation(libs.androidx.ui)
    implementation(libs.androidx.ui.graphics)
    implementation(libs.androidx.ui.tooling.preview)
    implementation(libs.androidx.material3)
    testImplementation(libs.junit)
    implementation(libs.androidx.material.icons.extended)
    debugImplementation(libs.androidx.ui.tooling)

    implementation(libs.androidx.security.crypto)

    implementation(libs.kotlinx.serialization.json)
    implementation(libs.kotlinx.coroutines.play.services)
    implementation(libs.retrofit.core)
    implementation(libs.retrofit.kotlinx.serialization.converter)
    implementation(libs.okhttp.logging.interceptor)

    implementation(libs.play.services.location)
    implementation(libs.maplibre.android.sdk)

    // Draws the crew-code QR code (generation only; people scan it with their camera app).
    implementation(libs.zxing.core)

    // A race's group code, passed through the Play Store to a new install (.ai/plans/scan-and-run.md, step 5).
    implementation(libs.installreferrer)
}
