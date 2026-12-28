plugins {
    id("com.android.application")
    id("org.jetbrains.kotlin.android")
    id("org.jetbrains.kotlin.plugin.compose")
}

android {
    namespace = "io.github.andreche42.micmate"
    compileSdk = 36

    defaultConfig {
        applicationId = "io.github.andreche42.micmate"
        minSdk = 26
        targetSdk = 36
        // Bump together with ApkVersion in pc/MicMate.App/App.axaml.cs, or the PC won't update the phone.
        versionCode = 3
        versionName = "0.1.2"
        // CI builds an old version this way, to watch it update itself from GitHub.
        providers.gradleProperty("oldVersion").orNull?.let {
            versionCode = 1
            versionName = it
        }
    }

    val keystore = System.getenv("MICMATE_KEYSTORE")
    if (keystore != null) {
        signingConfigs.create("release") {
            storeFile = file(keystore)
            storePassword = System.getenv("MICMATE_KEYSTORE_PASSWORD")
            keyAlias = "micmate"
            keyPassword = System.getenv("MICMATE_KEYSTORE_PASSWORD")
        }
    }

    buildTypes {
        release {
            isMinifyEnabled = true
            isShrinkResources = true
            proguardFiles(getDefaultProguardFile("proguard-android-optimize.txt"))
            signingConfig = signingConfigs.findByName("release") ?: signingConfigs.getByName("debug")
        }
    }
    compileOptions {
        sourceCompatibility = JavaVersion.VERSION_17
        targetCompatibility = JavaVersion.VERSION_17
    }
    // What's new, shared with the Windows app.
    sourceSets["main"].assets.srcDir("../../news")
    buildFeatures.compose = true
    lint.warningsAsErrors = false
}

kotlin.compilerOptions.jvmTarget = org.jetbrains.kotlin.gradle.dsl.JvmTarget.JVM_17

dependencies {
    implementation(platform("androidx.compose:compose-bom:2025.06.01"))
    implementation("androidx.compose.material3:material3")
    implementation("androidx.compose.ui:ui")
    implementation("androidx.activity:activity-compose:1.10.1")
    implementation("androidx.core:core-ktx:1.16.0")
    implementation("androidx.lifecycle:lifecycle-runtime-compose:2.9.1")

}
