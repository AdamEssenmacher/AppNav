plugins {
    id("com.android.library") version "9.5.2"
    id("org.jetbrains.kotlin.plugin.compose") version "2.4.0"
}

android {
    namespace = "dev.adame.appnav"
    compileSdk = 36
    defaultConfig {
        minSdk = 24
        testInstrumentationRunner = "androidx.test.runner.AndroidJUnitRunner"
    }
    buildFeatures { compose = true }
}

dependencies {
    api("androidx.activity:activity-compose:1.13.0")
    implementation("androidx.compose.ui:ui:1.11.3")
    implementation("androidx.compose.foundation:foundation-layout:1.11.3")
    implementation("androidx.navigation3:navigation3-ui:1.2.1")
    implementation("androidx.compose.animation:animation:1.11.3")
    androidTestImplementation("junit:junit:4.13.2")
    androidTestImplementation("androidx.test:runner:1.7.0")
    androidTestImplementation("androidx.test:core:1.7.0")
}

tasks.register<Sync>("exportNavigation") {
    from(configurations.named("releaseRuntimeClasspath"))
    include("navigation3-*.aar")
    into(layout.buildDirectory.dir("navigation"))
}
