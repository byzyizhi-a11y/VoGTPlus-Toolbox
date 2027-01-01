package com.vogtplus.toolbox;

import android.content.Context;
import android.content.Intent;
import android.net.wifi.WifiConfiguration;
import android.net.wifi.WifiManager;
import android.provider.Settings;

import java.lang.reflect.Method;

/**
 * Wi-Fi hotspot (soft AP) control.
 *
 * Android 4.x: WifiManager.setWifiApEnabled() (hidden API) can be invoked via reflection
 *               by a normal app with CHANGE_WIFI_STATE (and WRITE_SETTINGS on some ROMs).
 * Android 5.0+: Google restricts programmatic tethering (TETHER_PRIVILEGED); normal apps
 *               cannot toggle it. We fall back to opening the system hotspot settings page.
 */
public class HotspotHelper {
    public static final String TETHER_SETTINGS_CLASS = "com.android.settings.TetherSettings";

    private static WifiManager wm(Context ctx) {
        try {
            return (WifiManager) ctx.getApplicationContext().getSystemService(Context.WIFI_SERVICE);
        } catch (Throwable t) {
            return null;
        }
    }

    /** Returns true if the hotspot state was changed successfully. */
    public static boolean toggle(Context ctx, boolean enable) {
        WifiManager w = wm(ctx);
        if (w == null) return false;
        try {
            WifiConfiguration cfg = null;
            try {
                Method g = WifiManager.class.getMethod("getWifiApConfiguration");
                Object o = g.invoke(w);
                if (o instanceof WifiConfiguration) cfg = (WifiConfiguration) o;
            } catch (Throwable ignored) {
            }
            if (cfg == null) {
                cfg = new WifiConfiguration();
                cfg.SSID = "VoGTPlus";
                cfg.allowedKeyManagement.clear();
                cfg.allowedKeyManagement.set(WifiConfiguration.KeyMgmt.NONE);
            }
            Method m = WifiManager.class.getMethod("setWifiApEnabled", WifiConfiguration.class, boolean.class);
            Object r = m.invoke(w, cfg, Boolean.valueOf(enable));
            boolean ok = r instanceof Boolean && ((Boolean) r).booleanValue();
            AppLog.d("热点: setWifiApEnabled(" + enable + ") -> " + r);
            return ok;
        } catch (Throwable t) {
            AppLog.d("热点: 反射调用不可用 (" + t.getClass().getSimpleName() + ": " + t.getMessage() + ")");
            return false;
        }
    }

    /** null = unknown, true/false = state (4.x reflection). */
    public static Boolean isEnabled(Context ctx) {
        WifiManager w = wm(ctx);
        if (w == null) return null;
        try {
            Method m = WifiManager.class.getMethod("isWifiApEnabled");
            Object r = m.invoke(w);
            if (r instanceof Boolean) return (Boolean) r;
        } catch (Throwable ignored) {
        }
        return null;
    }

    public static void openSettings(Context ctx) {
        try {
            Intent i = new Intent();
            i.setClassName("com.android.settings", TETHER_SETTINGS_CLASS);
            i.addFlags(Intent.FLAG_ACTIVITY_NEW_TASK);
            ctx.startActivity(i);
            AppLog.d("热点: 已打开系统热点设置");
            return;
        } catch (Throwable ignored) {
        }
        try {
            Intent i = new Intent("android.settings.WIRELESS_SETTINGS");
            i.addFlags(Intent.FLAG_ACTIVITY_NEW_TASK);
            ctx.startActivity(i);
            AppLog.d("热点: 已打开无线和网络设置");
            return;
        } catch (Throwable ignored) {
        }
        try {
            Intent i = new Intent(Settings.ACTION_SETTINGS);
            i.addFlags(Intent.FLAG_ACTIVITY_NEW_TASK);
            ctx.startActivity(i);
            AppLog.d("热点: 已打开系统设置");
        } catch (Throwable t) {
            AppLog.d("热点: 无法打开设置页 " + t);
        }
    }
}
