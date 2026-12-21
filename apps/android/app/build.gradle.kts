import java.util.Properties

plugins {
    id("com.android.application")
    id("org.jetbrains.kotlin.android")
    id("org.jetbrains.kotlin.plugin.compose")
}

// Version unique, partagée avec l'hôte Windows (gradle.properties ← scripts/release.py).
val appVersion = (project.findProperty("zelynk.version") as String?) ?: "0.1.0"
val versionParts = appVersion.substringBefore('-').split('.').map { it.toIntOrNull() ?: 0 }
// Code de version : MMM.mmm.ppp suivi de 2 chiffres (bêta.N → N, version stable → 99), toujours croissant.
val preNumber = appVersion.substringAfter('-', "").let { l -> if (l.isEmpty()) 99 else (Regex("\\d+").findAll(l).lastOrNull()?.value?.toIntOrNull() ?: 0).coerceIn(0, 98) }
val appVersionCode = (versionParts[0] * 1_000_000 + versionParts.getOrElse(1) { 0 } * 1_000 + versionParts.getOrElse(2) { 0 }) * 100 + preNumber

// Clé de signature hors du dépôt : ../../signing/android.properties (poste local)
// ou variables d'environnement ZELYNK_KEYSTORE / ZELYNK_KEYSTORE_PASSWORD (CI, si les secrets existent).
val signingProps = Properties().apply {
    val f = rootProject.file("../../signing/android.properties")
    if (f.exists()) f.inputStream().use { load(it) }
}
val keystorePath = System.getenv("ZELYNK_KEYSTORE") ?: signingProps.getProperty("storeFile")?.let { rootProject.file("../../signing/$it").path }
val keystorePassword = System.getenv("ZELYNK_KEYSTORE_PASSWORD") ?: signingProps.getProperty("password")
val canSign = keystorePath != null && keystorePassword != null && file(keystorePath).exists()

android {
    namespace = "com.zelyvaro.zelynk"
    compileSdk {
        version = release(37) { minorApiLevel = 1 }
    }

    defaultConfig {
        applicationId = "com.zelyvaro.zelynk"
        minSdk = 26
        targetSdk = 36
        versionCode = appVersionCode
        versionName = appVersion
    }

    // Seules les langues de ZeLynk (les bibliothèques en apportent des dizaines d'autres).
    androidResources {
        localeFilters += listOf("en", "fr")
    }

    signingConfigs {
        if (canSign) {
            create("release") {
                storeFile = file(keystorePath!!)
                storePassword = keystorePassword
                keyAlias = "zelynk"
                keyPassword = keystorePassword
            }
        }
    }

    buildTypes {
        release {
            isMinifyEnabled = true
            isShrinkResources = true
            proguardFiles(getDefaultProguardFile("proguard-android-optimize.txt"), "proguard-rules.pro")
            if (canSign) signingConfig = signingConfigs.getByName("release")
        }
        debug {
            applicationIdSuffix = ".debug"
        }
    }

    compileOptions {
        sourceCompatibility = JavaVersion.VERSION_17
        targetCompatibility = JavaVersion.VERSION_17
    }
    buildFeatures {
        compose = true
        buildConfig = true
    }
    androidResources {
        @Suppress("UnstableApiUsage")
        generateLocaleConfig = true
    }
    lint {
        abortOnError = true
        checkReleaseBuilds = true
        warningsAsErrors = false
        disable += setOf("GradleDependency", "NewerVersionAvailable", "AndroidGradlePluginVersion", "OldTargetApi")
    }
    packaging {
        resources.excludes += setOf("META-INF/*.kotlin_module", "META-INF/AL2.0", "META-INF/LGPL2.1")
    }
}

kotlin {
    jvmToolchain(17)
}

dependencies {
    val bom = platform("androidx.compose:compose-bom:2026.12.00")
    implementation(bom)
    implementation("androidx.core:core-ktx:1.20.0")
    implementation("androidx.appcompat:appcompat:1.8.0")
    implementation("androidx.activity:activity-compose:1.13.1")
    implementation("androidx.lifecycle:lifecycle-runtime-compose:2.11.1")
    implementation("androidx.compose.ui:ui")
    implementation("androidx.compose.foundation:foundation")
    implementation("androidx.compose.material3:material3")
    implementation("androidx.compose.material:material-icons-extended")
    implementation("org.jetbrains.kotlinx:kotlinx-coroutines-android:1.11.0")
    implementation("androidx.camera:camera-camera2:1.7.0")
    implementation("androidx.camera:camera-lifecycle:1.7.0")
    implementation("androidx.camera:camera-view:1.7.0")
    implementation("com.google.zxing:core:3.5.3")

    testImplementation("junit:junit:4.13.2")
}
