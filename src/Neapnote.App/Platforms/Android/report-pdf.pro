# The report's PDF helper is called by name through JNI (AndroidReportExport): keep the class, its method and its
# callbacks under their original names.
-keep class android.print.NeapnotePdfWriter { *; }
-keep class android.print.NeapnotePdfWriter$* { *; }
