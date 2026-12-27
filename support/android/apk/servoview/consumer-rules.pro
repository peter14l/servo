# Keep ServoView public API and JNI-invoked native/callback classes intact
# when an embedding application enables R8/ProGuard minification.
-keep class org.servo.servoview.** { *; }
-keepclasseswithmembernames class org.servo.servoview.** {
    native <methods>;
}
