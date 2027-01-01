plugins {
    id("com.android.application")
    id("org.jetbrains.kotlin.android")
    id("org.jetbrains.kotlin.plugin.compose")
}

android {
    namespace = "com.vogtplus.toolbox"
    compileSdk = 34

    defaultConfig {
        applicationId = "com.vogtplus.toolbox"
        minSdk = 21
        targetSdk = 28
        versionCode = 2
        versionName = "2.0.0"
    }

    val legacyKeystore = rootProject.file("../android/vogtplus.keystore")
    signingConfigs {
        if (legacyKeystore.exists()) {
            create("release") {
                storeFile = legacyKeystore
                storePassword = "vogtplus123"
                keyAlias = "vogtplus"
                keyPassword = "vogtplus123"
            }
        }
    }

    buildTypes {
        release {
            isMinifyEnabled = false
            signingConfig = if (legacyKeystore.exists()) {
                signingConfigs.getByName("release")
            } else {
                signingConfigs.getByName("debug")
            }
        }
    }

    compileOptions {
        sourceCompatibility = JavaVersion.VERSION_17
        targetCompatibility = JavaVersion.VERSION_17
    }
    kotlinOptions {
        jvmTarget = "17"
    }
    buildFeatures {
        compose = true
    }
    lint {
        // We sideload the APK (not publishing to Google Play); targetSdk 28 keeps the
        // legacy-compatible behavior on Android 5.0-13. Skip the Play-only lint gate.
        checkReleaseBuilds = false
        abortOnError = false
    }
}

dependencies {
    implementation(platform("androidx.compose:compose-bom:2024.09.03"))
    implementation("androidx.core:core-ktx:1.13.1")
    implementation("androidx.activity:activity-compose:1.9.2")
    implementation("androidx.lifecycle:lifecycle-viewmodel-compose:2.8.6")
    implementation("androidx.compose.ui:ui")
    implementation("androidx.compose.ui:ui-tooling-preview")
    implementation("androidx.compose.foundation:foundation")
    implementation("androidx.compose.material3:material3")
    implementation("androidx.compose.material:material-icons-core")
    debugImplementation("androidx.compose.ui:ui-tooling")
}
