plugins {
    id("com.android.application")
}

android {
    namespace = "com.arno.scpanel"
    compileSdk = 37

    defaultConfig {
        applicationId = "com.arno.scpanel"
        minSdk = 26
        targetSdk = 36
        versionCode = 3
        versionName = "0.2.0"
    }

    buildTypes {
        release {
            isMinifyEnabled = false
        }
    }

    compileOptions {
        sourceCompatibility = JavaVersion.VERSION_17
        targetCompatibility = JavaVersion.VERSION_17
    }
}

dependencies {
    // Google's QR scanner: Play services shows the camera, so the app needs no camera permission.
    implementation("com.google.android.gms:play-services-code-scanner:16.1.0")
}
