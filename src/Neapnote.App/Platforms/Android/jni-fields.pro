# Managed bindings read Java fields by name through JNI (for example the INSTANCE of a Kotlin object, a Companion or an
# enum constant), which R8 cannot see, and the generated keep rules list only methods. Keep public static fields of a
# reference type, so such a read cannot fail at run time. Primitive constants are left out: the bindings compile their
# values in and never read them, and keeping them all would cost more shrinking than Google Play allows.
# No allowoptimization: R8 could otherwise drop the write in the static initializer and leave the field null.
-keepclassmembers class ** { public static ** *; }
