package com.vogtplus.toolbox;

import android.app.Notification;
import android.app.NotificationChannel;
import android.app.NotificationManager;
import android.app.PendingIntent;
import android.app.Service;
import android.content.Context;

/** Notification channel helper, only loaded on Android 8.0+ (API 26). */
public class Notif26 {
    public static Notification build(Service s, String channel, String state, PendingIntent pi,
                                     int smallIcon) {
        NotificationManager nm =
                (NotificationManager) s.getSystemService(Context.NOTIFICATION_SERVICE);
        NotificationChannel ch = new NotificationChannel(channel, "VoGT+ ECM", NotificationManager.IMPORTANCE_LOW);
        ch.setShowBadge(false);
        nm.createNotificationChannel(ch);
        return new Notification.Builder(s, channel)
                .setSmallIcon(smallIcon)
                .setContentTitle("VoGT+ ECM 上网")
                .setContentText(state)
                .setOngoing(true)
                .setContentIntent(pi)
                .build();
    }
}
