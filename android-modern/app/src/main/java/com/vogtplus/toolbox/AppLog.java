package com.vogtplus.toolbox;

import java.util.ArrayList;

/** Tiny in-process log hub: service + activity + helper classes write here. */
public class AppLog {
    public interface Sink {
        void onLog(String line);
    }

    private static final ArrayList<String> BUF = new ArrayList<String>();
    private static volatile Sink sink;
    private static final java.text.SimpleDateFormat TIME =
            new java.text.SimpleDateFormat("HH:mm:ss", java.util.Locale.US);

    public static void setSink(Sink s) {
        synchronized (BUF) {
            sink = s;
            if (s != null) {
                for (int i = 0; i < BUF.size(); i++) {
                    try {
                        s.onLog(BUF.get(i));
                    } catch (Throwable ignored) {
                    }
                }
            }
        }
    }

    public static void d(String msg) {
        try {
            android.util.Log.d("VoGTPlus", msg);
        } catch (Throwable ignored) {
        }
        String line = TIME.format(new java.util.Date()) + "  " + msg;
        synchronized (BUF) {
            BUF.add(line);
            if (BUF.size() > 600) BUF.remove(0);
        }
        Sink s = sink;
        if (s != null) {
            try {
                s.onLog(line);
            } catch (Throwable ignored) {
            }
        }
    }

    public static String dump() {
        StringBuilder sb = new StringBuilder();
        synchronized (BUF) {
            for (int i = 0; i < BUF.size(); i++) sb.append(BUF.get(i)).append('\n');
        }
        return sb.toString();
    }
}
