package android.print;

import android.os.Bundle;
import android.os.CancellationSignal;
import android.os.ParcelFileDescriptor;
import android.webkit.ValueCallback;

/**
 * Writes the PrintDocumentAdapter of the report WebView straight into a file, without the print dialog (way
 * B of the probe). The constructors of LayoutResultCallback and WriteResultCallback are
 * package-private, so this class has to live in android.print: not an SDK way, it may stop working with an Android or
 * WebView version. The C# side calls write() by name through JNI (a keep rule protects the name) and catches every
 * failure, then offers the print dialog.
 *
 * The callback gets null on success, otherwise a fixed word for the step that failed, never a message of the
 * framework (it could carry content). It is called exactly once; a failure after that is ignored.
 */
public final class NeapnotePdfWriter {
    private NeapnotePdfWriter() {
    }

    public static void write(final PrintDocumentAdapter adapter, PrintAttributes attributes,
            final ParcelFileDescriptor target, final CancellationSignal cancel, final ValueCallback<String> done) {
        final boolean[] reported = new boolean[1];
        adapter.onStart();
        adapter.onLayout(null, attributes, cancel, new PrintDocumentAdapter.LayoutResultCallback() {
            @Override
            public void onLayoutFinished(PrintDocumentInfo info, boolean changed) {
                try {
                    adapter.onWrite(new PageRange[] { PageRange.ALL_PAGES }, target, cancel,
                            new PrintDocumentAdapter.WriteResultCallback() {
                                @Override
                                public void onWriteFinished(PageRange[] pages) {
                                    finish(adapter, done, reported, null);
                                }

                                @Override
                                public void onWriteFailed(CharSequence error) {
                                    finish(adapter, done, reported, "WriteFailed");
                                }

                                @Override
                                public void onWriteCancelled() {
                                    finish(adapter, done, reported, "WriteCancelled");
                                }
                            });
                } catch (RuntimeException | LinkageError e) {
                    finish(adapter, done, reported, e.getClass().getName());
                }
            }

            @Override
            public void onLayoutFailed(CharSequence error) {
                finish(adapter, done, reported, "LayoutFailed");
            }

            @Override
            public void onLayoutCancelled() {
                finish(adapter, done, reported, "LayoutCancelled");
            }
        }, new Bundle());
    }

    private static void finish(PrintDocumentAdapter adapter, ValueCallback<String> done, boolean[] reported,
            String failure) {
        if (reported[0]) {
            return;
        }

        reported[0] = true;
        try {
            adapter.onFinish();
        } catch (RuntimeException e) {
            // The file is complete or the step already failed; the adapter only cleans up here.
        }

        done.onReceiveValue(failure);
    }
}
