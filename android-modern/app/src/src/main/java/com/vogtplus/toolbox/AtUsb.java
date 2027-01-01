package com.vogtplus.toolbox;

import android.hardware.usb.UsbConstants;
import android.hardware.usb.UsbDevice;
import android.hardware.usb.UsbDeviceConnection;
import android.hardware.usb.UsbEndpoint;
import android.hardware.usb.UsbInterface;
import android.hardware.usb.UsbManager;

/**
 * AT command transport over the module's vendor-specific serial interfaces (MI_02 / MI_03).
 * Uses raw USB Host API (works on Android 3.1+, no root, no USB serial kernel driver).
 */
public class AtUsb {
    public static final int VID = 0x2CA3;
    public static final int PID = 0x4009;

    private UsbDeviceConnection conn;
    private UsbInterface intf;
    private UsbEndpoint epIn;
    private UsbEndpoint epOut;
    private UsbDevice dev;
    private final Object writeLock = new Object();

    public static UsbDevice findDevice(UsbManager um) {
        if (um == null) return null;
        try {
            for (UsbDevice d : um.getDeviceList().values()) {
                if (d.getVendorId() == VID && d.getProductId() == PID) return d;
            }
        } catch (Throwable ignored) {
        }
        return null;
    }

    public boolean open(UsbManager um, UsbDevice d) {
        close();
        if (um == null || d == null) return false;
        UsbDeviceConnection c;
        try {
            c = um.openDevice(d);
        } catch (Throwable t) {
            AppLog.d("AT: openDevice 异常 " + t);
            return false;
        }
        if (c == null) return false;

        UsbInterface chosen = null;
        UsbEndpoint in = null, out = null;
        for (int pass = 0; pass < 3 && chosen == null; pass++) {
            int want = (pass == 0) ? 2 : (pass == 1) ? 3 : -1;
            for (int i = 0; i < d.getInterfaceCount(); i++) {
                UsbInterface it = d.getInterface(i);
                if (want >= 0) {
                    if (it.getId() != want) continue;
                } else {
                    if (it.getInterfaceClass() != UsbConstants.USB_CLASS_VENDOR_SPEC) continue;
                    if (it.getInterfaceSubclass() != 0) continue;
                    if (it.getId() == 0 || it.getId() == 1) continue;
                }
                UsbEndpoint ei = null, eo = null;
                for (int e = 0; e < it.getEndpointCount(); e++) {
                    UsbEndpoint ep = it.getEndpoint(e);
                    if (ep.getType() == UsbConstants.USB_ENDPOINT_XFER_BULK) {
                        if (ep.getDirection() == UsbConstants.USB_DIR_IN) ei = ep;
                        else eo = ep;
                    }
                }
                if (ei != null && eo != null) {
                    chosen = it;
                    in = ei;
                    out = eo;
                    break;
                }
            }
        }
        if (chosen == null) {
            try { c.close(); } catch (Throwable ignored) {}
            AppLog.d("AT: 未找到 AT 接口（ff/00/00）");
            return false;
        }
        boolean claimed;
        try {
            claimed = c.claimInterface(chosen, true);
        } catch (Throwable t) {
            claimed = false;
        }
        if (!claimed) {
            try { c.close(); } catch (Throwable ignored) {}
            AppLog.d("AT: claimInterface 失败 (if=" + chosen.getId() + ")");
            return false;
        }
        conn = c;
        intf = chosen;
        epIn = in;
        epOut = out;
        dev = d;
        AppLog.d("AT: 已打开接口 MI_" + String.format("%02d", chosen.getId()));
        return true;
    }

    /** Wake sequence observed on NL668T-GL: ATI -> AT -> ATE0. */
    public boolean wake() {
        if (conn == null) return false;
        send("ATI", 1200);
        String r = send("AT", 1500);
        send("ATE0", 800);
        boolean ok = r != null && r.toUpperCase().contains("OK");
        if (!ok) {
            r = send("AT", 800);
            ok = r != null && r.toUpperCase().contains("OK");
        }
        return ok;
    }

    public String send(String cmd, int timeoutMs) {
        if (conn == null || epIn == null || epOut == null) return "";
        StringBuilder sb = new StringBuilder();
        synchronized (writeLock) {
            byte[] data = (cmd + "\r").getBytes();
            try {
                conn.bulkTransfer(epOut, data, data.length, 1500);
            } catch (Throwable t) {
                return "";
            }
            byte[] buf = new byte[4096];
            long end = System.currentTimeMillis() + timeoutMs;
            while (System.currentTimeMillis() < end) {
                int n;
                try {
                    n = conn.bulkTransfer(epIn, buf, buf.length, 120);
                } catch (Throwable t) {
                    break;
                }
                if (n > 0) {
                    sb.append(new String(buf, 0, n));
                    if (isComplete(sb.toString())) break;
                } else if (n < -1) {
                    break;
                }
            }
        }
        return sb.toString();
    }

    /**
     * Send a command that waits for the '>' prompt (AT+CMGS), then send the PDU payload
     * followed by Ctrl-Z and read the final response.
     */
    public String sendPrompt(String cmd, String payload, int timeoutMs) {
        if (conn == null || epIn == null || epOut == null) return "";
        StringBuilder sb = new StringBuilder();
        synchronized (writeLock) {
            byte[] data = (cmd + "\r").getBytes();
            try {
                conn.bulkTransfer(epOut, data, data.length, 1500);
            } catch (Throwable t) {
                return "";
            }
            byte[] buf = new byte[4096];
            boolean prompt = false;
            long end = System.currentTimeMillis() + 6000;
            while (System.currentTimeMillis() < end) {
                int n;
                try {
                    n = conn.bulkTransfer(epIn, buf, buf.length, 120);
                } catch (Throwable t) {
                    break;
                }
                if (n > 0) {
                    sb.append(new String(buf, 0, n));
                    String cur = sb.toString();
                    if (cur.contains(">") || cur.contains("ERROR") || cur.contains("COMMAND NOT SUPPORT")) {
                        prompt = cur.contains(">");
                        break;
                    }
                }
            }
            if (!prompt) return sb.toString();
            try {
                byte[] p = (payload + "\u001A").getBytes();
                conn.bulkTransfer(epOut, p, p.length, 1500);
            } catch (Throwable t) {
                return sb.toString();
            }
            long end2 = System.currentTimeMillis() + timeoutMs;
            while (System.currentTimeMillis() < end2) {
                int n;
                try {
                    n = conn.bulkTransfer(epIn, buf, buf.length, 120);
                } catch (Throwable t) {
                    break;
                }
                if (n > 0) {
                    sb.append(new String(buf, 0, n));
                    if (isComplete(sb.toString())) break;
                }
            }
        }
        return sb.toString();
    }

    private static boolean isComplete(String s) {
        if (s.contains("\r\nOK\r\n") || s.contains("\r\nERROR\r\n")) return true;
        if (s.contains("+CME ERROR") || s.contains("+CMS ERROR") || s.contains("NO CARRIER")) return true;
        String t = s.trim();
        return t.endsWith("OK") || t.endsWith("ERROR");
    }

    public void close() {
        try {
            if (conn != null && intf != null) conn.releaseInterface(intf);
        } catch (Throwable ignored) {
        }
        try {
            if (conn != null) conn.close();
        } catch (Throwable ignored) {
        }
        conn = null;
        intf = null;
        epIn = null;
        epOut = null;
        dev = null;
    }

    public boolean isOpen() {
        return conn != null;
    }

    public UsbDevice device() {
        return dev;
    }
}
