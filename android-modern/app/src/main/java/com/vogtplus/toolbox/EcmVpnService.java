package com.vogtplus.toolbox;

import android.app.Notification;
import android.app.PendingIntent;
import android.content.Context;
import android.content.Intent;
import android.hardware.usb.UsbConstants;
import android.hardware.usb.UsbDevice;
import android.hardware.usb.UsbDeviceConnection;
import android.hardware.usb.UsbEndpoint;
import android.hardware.usb.UsbInterface;
import android.hardware.usb.UsbManager;
import android.net.VpnService;
import android.os.Build;
import android.os.ParcelFileDescriptor;

import java.io.FileInputStream;
import java.io.FileOutputStream;
import java.util.Arrays;
import java.util.Random;

/**
 * User-space CDC-ECM bridge for the DJI Cellular Dongle 2 (NL668T-GL, mode 31).
 *
 * Flow: open the CDC-ECM function (comm interface 02/06 + data interface 0a, alt 1),
 * run a tiny DHCP client over raw Ethernet frames, resolve the gateway MAC with ARP,
 * establish a VpnService TUN, then forward IP packets between the TUN and the ECM
 * bulk endpoints. No kernel cdc_ether / no root required (Android 4.0+, API 14).
 */
public class EcmVpnService extends VpnService {
    public static final String ACTION_START = "com.vogtplus.toolbox.action.ECM_START";
    public static final String ACTION_STOP = "com.vogtplus.toolbox.action.ECM_STOP";
    /** Broadcast with extra "state" whenever the bridge state changes. */
    public static final String ACTION_STATE = "com.vogtplus.toolbox.action.ECM_STATE";

    private static final int NOTIF_ID = 41;
    private static final String CHANNEL = "vogt_ecm";

    private volatile boolean stop;
    private Thread worker;
    private Thread tunThread;

    private volatile UsbDeviceConnection conn;
    private UsbInterface commIntf;
    private UsbInterface dataIntf;
    private volatile UsbEndpoint epIn;
    private volatile UsbEndpoint epOut;

    private ParcelFileDescriptor tun;
    private volatile FileInputStream tunIn;
    private volatile FileOutputStream tunOut;

    private final Object writeLock = new Object();
    private final byte[] ourMac = new byte[]{0x02, 0x00, 0x00, 0x00, 0x00, 0x01};
    private final byte[] gwMac = new byte[6];
    private volatile boolean gwKnown;

    private byte[] ourIp;
    private byte[] gwIp;
    private byte[] dns1;
    private byte[] dns2;
    private int prefix = 24;

    private volatile String state = "正在启动…";
    private volatile boolean foregroundStarted;

    @Override
    public int onStartCommand(Intent intent, int flags, int startId) {
        String action = intent != null ? intent.getAction() : null;
        if (ACTION_STOP.equals(action)) {
            stopBridge();
            stopSelf();
            return START_NOT_STICKY;
        }
        startForegroundCompat();
        if (worker == null || !worker.isAlive()) {
            stop = false;
            worker = new Thread(new Runnable() {
                public void run() {
                    runBridge();
                }
            }, "ecm-bridge");
            worker.start();
        }
        return START_NOT_STICKY;
    }

    @Override
    public void onRevoke() {
        stopBridge();
        stopSelf();
    }

    @Override
    public void onDestroy() {
        stopBridge();
        super.onDestroy();
    }

    // ------------------------------------------------------------ notification
    private Notification buildNotification() {
        PendingIntent pi = PendingIntent.getActivity(this, 0,
                new Intent(this, MainActivity.class), 0);
        if (Build.VERSION.SDK_INT >= 26) {
            return Notif26.build(this, CHANNEL, state, pi, R.drawable.ic_launcher);
        }
        return new Notification.Builder(this)
                .setSmallIcon(R.drawable.ic_launcher)
                .setContentTitle("VoGT+ ECM 上网")
                .setContentText(state)
                .setOngoing(true)
                .setContentIntent(pi)
                .build();
    }

    private void startForegroundCompat() {
        try {
            startForeground(NOTIF_ID, buildNotification());
            foregroundStarted = true;
        } catch (Throwable t) {
            AppLog.d("ECM: 前台通知失败 " + t);
        }
    }

    private void setState(String s) {
        state = s;
        AppLog.d("ECM: " + s);
        try {
            Intent st = new Intent(ACTION_STATE);
            st.putExtra("state", s);
            st.setPackage(getPackageName());
            sendBroadcast(st);
        } catch (Throwable ignored) {
        }
        if (foregroundStarted) {
            try {
                startForeground(NOTIF_ID, buildNotification());
            } catch (Throwable ignored) {
            }
        }
    }

    // ------------------------------------------------------------ bridge
    private void runBridge() {
        try {
            UsbManager um = (UsbManager) getSystemService(Context.USB_SERVICE);
            UsbDevice dev = AtUsb.findDevice(um);
            if (dev == null) {
                setState("未找到模块");
                return;
            }
            if (um == null || !um.hasPermission(dev)) {
                setState("没有 USB 权限");
                return;
            }
            UsbDeviceConnection c;
            try {
                c = um.openDevice(dev);
            } catch (Throwable t) {
                c = null;
            }
            if (c == null) {
                setState("打开 USB 失败");
                return;
            }

            UsbInterface comm = null;
            UsbInterface data = null;
            for (int i = 0; i < dev.getInterfaceCount(); i++) {
                UsbInterface it = dev.getInterface(i);
                int cls = it.getInterfaceClass();
                if (cls == 2 && it.getInterfaceSubclass() == 6 && comm == null) {
                    comm = it;
                }
                // The data interface alternate setting with the bulk IN/OUT endpoints
                if (cls == 0x0A && hasBulkInOut(it) && data == null) {
                    data = it;
                }
            }
            if (data == null && comm != null) {
                for (int i = 0; i < dev.getInterfaceCount(); i++) {
                    UsbInterface it = dev.getInterface(i);
                    if (it.getId() == comm.getId() + 1 && hasBulkInOut(it)) {
                        data = it;
                        break;
                    }
                }
            }
            if (comm == null || data == null) {
                setState("缺少 CDC-ECM 接口（请先切到 USB 模式 31）");
                return;
            }
            if (!c.claimInterface(comm, true)) {
                setState("claim CDC-ECM comm 失败");
                return;
            }
            if (!c.claimInterface(data, true)) {
                setState("claim CDC-ECM data 失败");
                return;
            }
            // Select the ECM data alternate setting (standard CDC-ECM: alt 1).
            // Modern APK has minSdk 21, so UsbDeviceConnection.setInterface() is available;
            // fall back to a raw SET_INTERFACE control transfer if it fails.
            boolean altOk = false;
            try {
                altOk = c.setInterface(data);
            } catch (Throwable t) {
                AppLog.d("ECM: setInterface 异常 " + t);
            }
            AppLog.d("ECM: setInterface if=" + data.getId() + " -> " + altOk);
            if (!altOk) {
                int altRc;
                try {
                    altRc = c.controlTransfer(0x01, 0x0B, 1, data.getId(), new byte[0], 0, 1000);
                } catch (Throwable t) {
                    altRc = -1;
                    AppLog.d("ECM: SET_INTERFACE 异常 " + t);
                }
                AppLog.d("ECM: SET_INTERFACE alt=1 if=" + data.getId() + " -> " + altRc);
            }
            UsbEndpoint in = null, out = null;
            for (int e = 0; e < data.getEndpointCount(); e++) {
                UsbEndpoint ep = data.getEndpoint(e);
                if (ep.getType() == UsbConstants.USB_ENDPOINT_XFER_BULK) {
                    if (ep.getDirection() == UsbConstants.USB_DIR_IN) in = ep;
                    else out = ep;
                }
            }
            if (in == null || out == null) {
                setState("ECM 数据端点缺失");
                return;
            }
            conn = c;
            commIntf = comm;
            dataIntf = data;
            epIn = in;
            epOut = out;
            AppLog.d("ECM: 接口 comm=" + comm.getId() + " data=" + data.getId());

            setState("DHCP…");
            if (!doDhcp()) {
                setState("DHCP 失败（请确认已拨号 GTRNDIS=1,1）");
                return;
            }
            setState("解析网关 MAC…");
            if (gwIp == null) {
                setState("DHCP 未返回网关");
                return;
            }
            if (!resolveGateway()) {
                setState("ARP 失败（网关无响应）");
                return;
            }

            VpnService.Builder b = new VpnService.Builder();
            b.setSession("VoGT+ ECM");
            b.addAddress(FrameUtil.ip(ourIp), prefix);
            b.addRoute("0.0.0.0", 0);
            if (dns1 != null) b.addDnsServer(FrameUtil.ip(dns1));
            if (dns2 != null) b.addDnsServer(FrameUtil.ip(dns2));
            b.setMtu(1400);
            if (Build.VERSION.SDK_INT >= 21) b.setBlocking(true);
            ParcelFileDescriptor pfd;
            try {
                pfd = b.establish();
            } catch (Throwable t) {
                AppLog.d("ECM: establish 异常 " + t);
                pfd = null;
            }
            if (pfd == null) {
                setState("VPN 建立失败（未授权？）");
                return;
            }
            tun = pfd;
            tunIn = new FileInputStream(pfd.getFileDescriptor());
            tunOut = new FileOutputStream(pfd.getFileDescriptor());
            setState("已连接 " + FrameUtil.ip(ourIp) + "/" + prefix
                    + " GW=" + FrameUtil.ip(gwIp));
            tunThread = new Thread(new Runnable() {
                public void run() {
                    runTunLoop();
                }
            }, "ecm-tun");
            tunThread.start();

            byte[] buf = new byte[16384];
            while (!stop) {
                int n = readFrame(buf, 200);
                if (n > 0) {
                    try {
                        int type = FrameUtil.u16(buf, 12);
                        if (type == FrameUtil.ETH_ARP) handleArp(buf, n);
                        else if (type == FrameUtil.ETH_IPV4) handleIp(buf, n);
                    } catch (Throwable t) {
                        AppLog.d("ECM: 处理帧异常 " + t);
                    }
                }
            }
        } catch (Throwable t) {
            if (!stop) {
                AppLog.d("ECM: 异常 " + t);
                setState("发生异常");
            }
        } finally {
            if (!stop) {
                stop = true;
                stopBridge();
                stopSelf();
            }
        }
    }

    private void stopBridge() {
        stop = true;
        try {
            if (tunIn != null) tunIn.close();
        } catch (Throwable ignored) {
        }
        try {
            if (tunOut != null) tunOut.close();
        } catch (Throwable ignored) {
        }
        try {
            if (tun != null) tun.close();
        } catch (Throwable ignored) {
        }
        tunIn = null;
        tunOut = null;
        tun = null;
        UsbDeviceConnection c = conn;
        conn = null;
        if (c != null) {
            try {
                if (dataIntf != null) c.releaseInterface(dataIntf);
            } catch (Throwable ignored) {
            }
            try {
                if (commIntf != null) c.releaseInterface(commIntf);
            } catch (Throwable ignored) {
            }
            try {
                c.close();
            } catch (Throwable ignored) {
            }
        }
        commIntf = null;
        dataIntf = null;
        epIn = null;
        epOut = null;
        try {
            stopForeground(true);
        } catch (Throwable ignored) {
        }
        foregroundStarted = false;
    }

    private static boolean hasBulkInOut(UsbInterface it) {
        boolean in = false, out = false;
        for (int e = 0; e < it.getEndpointCount(); e++) {
            UsbEndpoint ep = it.getEndpoint(e);
            if (ep.getType() == UsbConstants.USB_ENDPOINT_XFER_BULK) {
                if (ep.getDirection() == UsbConstants.USB_DIR_IN) in = true;
                else out = true;
            }
        }
        return in && out;
    }

    private int readFrame(byte[] buf, int timeoutMs) {
        UsbDeviceConnection c = conn;
        UsbEndpoint e = epIn;
        if (c == null || e == null) return -1;
        try {
            return c.bulkTransfer(e, buf, buf.length, timeoutMs);
        } catch (Throwable t) {
            return -2;
        }
    }

    private boolean sendFrame(byte[] f) {
        UsbDeviceConnection c = conn;
        UsbEndpoint e = epOut;
        if (c == null || e == null) return false;
        synchronized (writeLock) {
            try {
                int n = c.bulkTransfer(e, f, f.length, 1500);
                return n == f.length;
            } catch (Throwable t) {
                return false;
            }
        }
    }

    // ------------------------------------------------------------ DHCP
    private boolean doDhcp() {
        Random rnd = new Random();
        for (int attempt = 0; attempt < 8 && !stop; attempt++) {
            int xid = rnd.nextInt() & 0x7FFFFFFF;
            sendFrame(FrameUtil.dhcp(ourMac, xid, 1, null, null, "vogtplus"));
            FrameUtil.DhcpInfo offer = waitDhcp(xid, 2, 2000);
            if (offer == null) {
                AppLog.d("DHCP: 无 OFFER (" + (attempt + 1) + "/8)");
                continue;
            }
            FrameUtil.DhcpInfo ack = null;
            for (int r = 0; r < 3 && ack == null && !stop; r++) {
                sendFrame(FrameUtil.dhcp(ourMac, xid, 3, offer.yiaddr, offer.serverId, "vogtplus"));
                ack = waitDhcp(xid, 5, 1500);
            }
            if (ack == null) {
                AppLog.d("DHCP: 无 ACK，重试");
                continue;
            }
            ourIp = ack.yiaddr != null ? ack.yiaddr : offer.yiaddr;
            byte[] mask = ack.mask != null ? ack.mask : offer.mask;
            prefix = mask != null ? FrameUtil.prefixLength(mask) : 24;
            gwIp = ack.router != null ? ack.router : offer.router;
            if (gwIp == null && ack.serverId != null) gwIp = ack.serverId;
            if (gwIp == null && offer.serverId != null) gwIp = offer.serverId;
            if (ack.dns.size() > 0) dns1 = ack.dns.get(0);
            else if (offer.dns.size() > 0) dns1 = offer.dns.get(0);
            if (ack.dns.size() > 1) dns2 = ack.dns.get(1);
            else if (offer.dns.size() > 1) dns2 = offer.dns.get(1);
            if (ourIp == null) {
                AppLog.d("DHCP: 未拿到 IP");
                continue;
            }
            AppLog.d("DHCP: IP=" + FrameUtil.ip(ourIp) + "/" + prefix
                    + " GW=" + FrameUtil.ip(gwIp) + " DNS=" + FrameUtil.ip(dns1));
            return true;
        }
        return false;
    }

    private FrameUtil.DhcpInfo waitDhcp(int xid, int wantType, int timeoutMs) {
        byte[] buf = new byte[2048];
        long end = System.currentTimeMillis() + timeoutMs;
        while (System.currentTimeMillis() < end && !stop) {
            int n = readFrame(buf, 150);
            if (n > 0) {
                try {
                    FrameUtil.DhcpInfo info = FrameUtil.parseDhcp(Arrays.copyOf(buf, n), xid);
                    if (info != null && info.msgType == wantType) return info;
                } catch (Throwable ignored) {
                }
            }
        }
        return null;
    }

    // ------------------------------------------------------------ ARP
    private boolean resolveGateway() {
        byte[] buf = new byte[2048];
        for (int attempt = 0; attempt < 4 && !gwKnown && !stop; attempt++) {
            sendFrame(FrameUtil.arp(FrameUtil.BROADCAST, ourMac, ourIp, gwIp, true));
            long end = System.currentTimeMillis() + 1200;
            while (System.currentTimeMillis() < end && !gwKnown && !stop) {
                int n = readFrame(buf, 150);
                if (n > 0) {
                    try {
                        handleArp(buf, n);
                    } catch (Throwable ignored) {
                    }
                }
            }
        }
        return gwKnown;
    }

    private void handleArp(byte[] buf, int n) {
        Object[] a = FrameUtil.parseArp(buf, n);
        if (a == null) return;
        int op = ((Integer) a[0]).intValue();
        byte[] sha = (byte[]) a[1];
        byte[] spa = (byte[]) a[2];
        byte[] tpa = (byte[]) a[4];
        if (op == 2) {
            if (gwIp != null && Arrays.equals(spa, gwIp)) {
                System.arraycopy(sha, 0, gwMac, 0, 6);
                gwKnown = true;
                AppLog.d("ARP: 网关 MAC=" + FrameUtil.mac(gwMac));
            }
        } else if (op == 1) {
            if (ourIp != null && Arrays.equals(tpa, ourIp)) {
                sendFrame(FrameUtil.arp(sha, ourMac, ourIp, spa, false));
            }
        }
    }

    // ------------------------------------------------------------ forwarding
    private void handleIp(byte[] buf, int n) {
        if (n < 34) return;
        int ihl = (buf[14] & 0x0F) * 4;
        if (ihl < 20) return;
        int tot = ((buf[16] & 0xFF) << 8) | (buf[17] & 0xFF);
        if (tot < ihl) return;
        int avail = n - 14;
        int len = Math.min(tot, avail);
        FileOutputStream o = tunOut;
        if (o == null) return;
        try {
            o.write(buf, 14, len);
            o.flush();
        } catch (Throwable t) {
            if (!stop) AppLog.d("ECM: 写 TUN 失败 " + t);
        }
    }

    private void runTunLoop() {
        byte[] buf = new byte[32767];
        FileInputStream in = tunIn;
        while (!stop && in != null) {
            int n;
            try {
                n = in.read(buf);
            } catch (Throwable t) {
                if (!stop) AppLog.d("ECM: TUN 读取结束 " + t);
                break;
            }
            if (n <= 0) {
                try {
                    Thread.sleep(10);
                } catch (InterruptedException e) {
                    break;
                }
                continue;
            }
            if ((buf[0] & 0xF0) != 0x40) continue;
            if (!gwKnown) continue;
            byte[] pkt = Arrays.copyOf(buf, n);
            sendFrame(FrameUtil.eth(gwMac, ourMac, FrameUtil.ETH_IPV4, pkt));
        }
    }
}
