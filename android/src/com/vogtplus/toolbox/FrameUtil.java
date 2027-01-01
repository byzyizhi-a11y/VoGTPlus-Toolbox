package com.vogtplus.toolbox;

import java.io.ByteArrayOutputStream;
import java.util.ArrayList;
import java.util.List;

/**
 * Ethernet / ARP / IPv4 / UDP / DHCP helpers for the user-space CDC-ECM bridge.
 * Pure Java, no Android dependencies (works on API 14+).
 */
public class FrameUtil {
    public static final int ETH_IPV4 = 0x0800;
    public static final int ETH_ARP = 0x0806;

    public static final byte[] BROADCAST = new byte[]{
            (byte) 0xFF, (byte) 0xFF, (byte) 0xFF, (byte) 0xFF, (byte) 0xFF, (byte) 0xFF};

    public static class DhcpInfo {
        public int msgType;
        public byte[] yiaddr;
        public byte[] mask;
        public byte[] router;
        public byte[] serverId;
        public List<byte[]> dns = new ArrayList<byte[]>();
        public int leaseSeconds;
    }

    public static int u16(byte[] b, int off) {
        return ((b[off] & 0xFF) << 8) | (b[off + 1] & 0xFF);
    }

    public static int u32(byte[] b, int off) {
        return ((b[off] & 0xFF) << 24) | ((b[off + 1] & 0xFF) << 16)
                | ((b[off + 2] & 0xFF) << 8) | (b[off + 3] & 0xFF);
    }

    public static byte[] ip(String s) {
        String[] p = s.trim().split("\\.");
        byte[] r = new byte[4];
        for (int i = 0; i < 4 && i < p.length; i++) {
            try {
                r[i] = (byte) Integer.parseInt(p[i]);
            } catch (NumberFormatException e) {
                r[i] = 0;
            }
        }
        return r;
    }

    public static String ip(byte[] b) {
        if (b == null || b.length < 4) return "";
        return (b[0] & 0xFF) + "." + (b[1] & 0xFF) + "." + (b[2] & 0xFF) + "." + (b[3] & 0xFF);
    }

    public static String mac(byte[] b) {
        if (b == null || b.length < 6) return "?";
        StringBuilder sb = new StringBuilder();
        for (int i = 0; i < 6; i++) {
            if (i > 0) sb.append(':');
            String h = Integer.toHexString(b[i] & 0xFF);
            if (h.length() < 2) sb.append('0');
            sb.append(h);
        }
        return sb.toString();
    }

    /** Build an Ethernet frame (padded to 60 bytes). */
    public static byte[] eth(byte[] dst, byte[] src, int type, byte[] payload) {
        int total = 14 + payload.length;
        if (total < 60) total = 60;
        byte[] f = new byte[total];
        System.arraycopy(dst, 0, f, 0, 6);
        System.arraycopy(src, 0, f, 6, 6);
        f[12] = (byte) ((type >> 8) & 0xFF);
        f[13] = (byte) (type & 0xFF);
        System.arraycopy(payload, 0, f, 14, payload.length);
        return f;
    }

    public static int inetChecksum(byte[] data, int off, int len) {
        int sum = 0;
        int i = off;
        int n = len;
        while (n > 1) {
            sum += ((data[i] & 0xFF) << 8) | (data[i + 1] & 0xFF);
            i += 2;
            n -= 2;
        }
        if (n == 1) sum += (data[i] & 0xFF) << 8;
        while ((sum >> 16) != 0) sum = (sum & 0xFFFF) + (sum >> 16);
        return (~sum) & 0xFFFF;
    }

    private static int udpChecksum(byte[] srcIp, byte[] dstIp, byte[] udp, int len) {
        int sum = 0;
        for (int i = 0; i < 4; i += 2) sum += ((srcIp[i] & 0xFF) << 8) | (srcIp[i + 1] & 0xFF);
        for (int i = 0; i < 4; i += 2) sum += ((dstIp[i] & 0xFF) << 8) | (dstIp[i + 1] & 0xFF);
        sum += 17;
        sum += len;
        for (int i = 0; i < len; i += 2) {
            int hi = udp[i] & 0xFF;
            int lo = (i + 1 < len) ? (udp[i + 1] & 0xFF) : 0;
            sum += (hi << 8) | lo;
        }
        while ((sum >> 16) != 0) sum = (sum & 0xFFFF) + (sum >> 16);
        sum = (~sum) & 0xFFFF;
        if (sum == 0) sum = 0xFFFF;
        return sum;
    }

    /** Build an IPv4 + UDP packet. */
    public static byte[] ipv4Udp(byte[] srcIp, byte[] dstIp, int srcPort, int dstPort,
                                 byte[] payload, boolean calcUdpChecksum) {
        int udpLen = 8 + payload.length;
        int ipLen = 20 + udpLen;
        byte[] p = new byte[ipLen];
        p[0] = 0x45;
        p[1] = 0;
        p[2] = (byte) ((ipLen >> 8) & 0xFF);
        p[3] = (byte) (ipLen & 0xFF);
        p[4] = 0;
        p[5] = 0;
        p[6] = 0x40; // DF
        p[7] = 0;
        p[8] = 64; // TTL
        p[9] = 17; // UDP
        System.arraycopy(srcIp, 0, p, 12, 4);
        System.arraycopy(dstIp, 0, p, 16, 4);
        int c = inetChecksum(p, 0, 20);
        p[10] = (byte) ((c >> 8) & 0xFF);
        p[11] = (byte) (c & 0xFF);
        int u = 20;
        p[u] = (byte) ((srcPort >> 8) & 0xFF);
        p[u + 1] = (byte) (srcPort & 0xFF);
        p[u + 2] = (byte) ((dstPort >> 8) & 0xFF);
        p[u + 3] = (byte) (dstPort & 0xFF);
        p[u + 4] = (byte) ((udpLen >> 8) & 0xFF);
        p[u + 5] = (byte) (udpLen & 0xFF);
        p[u + 6] = 0;
        p[u + 7] = 0;
        System.arraycopy(payload, 0, p, u + 8, payload.length);
        if (calcUdpChecksum) {
            int uc = udpChecksum(srcIp, dstIp, java.util.Arrays.copyOfRange(p, u, u + udpLen), udpLen);
            p[u + 6] = (byte) ((uc >> 8) & 0xFF);
            p[u + 7] = (byte) (uc & 0xFF);
        }
        return p;
    }

    /** Build an ARP request (dst=broadcast, target IP) or reply. */
    public static byte[] arp(byte[] dstMac, byte[] srcMac, byte[] srcIp, byte[] dstIp,
                             boolean request) {
        byte[] pa = new byte[28];
        pa[0] = 0;
        pa[1] = 1; // Ethernet
        pa[2] = 8;
        pa[3] = 0; // IPv4
        pa[4] = 6;
        pa[5] = 4;
        pa[6] = 0;
        pa[7] = (byte) (request ? 1 : 2);
        System.arraycopy(srcMac, 0, pa, 8, 6);
        System.arraycopy(srcIp, 0, pa, 14, 4);
        if (request) {
            // target MAC remains zero
        } else {
            System.arraycopy(dstMac, 0, pa, 18, 6);
        }
        System.arraycopy(dstIp, 0, pa, 24, 4);
        return eth(dstMac, srcMac, ETH_ARP, pa);
    }

    /** Parse an ARP frame into: [op, senderMac(6), senderIp(4), targetMac(6), targetIp(4)] or null. */
    public static Object[] parseArp(byte[] frame, int len) {
        if (len < 42) return null;
        if (u16(frame, 12) != ETH_ARP) return null;
        if (u16(frame, 14) != 1 || u16(frame, 16) != 0x0800) return null;
        if (frame[18] != 6 || frame[19] != 4) return null;
        int op = u16(frame, 20);
        byte[] sha = java.util.Arrays.copyOfRange(frame, 22, 28);
        byte[] spa = java.util.Arrays.copyOfRange(frame, 28, 32);
        byte[] tha = java.util.Arrays.copyOfRange(frame, 32, 38);
        byte[] tpa = java.util.Arrays.copyOfRange(frame, 38, 42);
        return new Object[]{Integer.valueOf(op), sha, spa, tha, tpa};
    }

    /** Build a DHCP Ethernet frame (DISCOVER=1 / REQUEST=3). */
    public static byte[] dhcp(byte[] ourMac, int xid, int msgType, byte[] requestedIp,
                              byte[] serverId, String hostname) {
        ByteArrayOutputStream o = new ByteArrayOutputStream();
        o.write(1);      // op: BOOTREQUEST
        o.write(1);      // htype: Ethernet
        o.write(6);      // hlen
        o.write(0);      // hops
        o.write((xid >> 24) & 0xFF);
        o.write((xid >> 16) & 0xFF);
        o.write((xid >> 8) & 0xFF);
        o.write(xid & 0xFF);
        o.write(0); o.write(0); // secs
        o.write(0x80); o.write(0x00); // flags: broadcast
        for (int i = 0; i < 16; i++) o.write(0); // ciaddr/yiaddr/siaddr/giaddr
        o.write(ourMac, 0, 6);
        for (int i = 0; i < 10; i++) o.write(0); // chaddr padding
        for (int i = 0; i < 192; i++) o.write(0); // sname + file
        o.write(99); o.write(130); o.write(83); o.write(99); // magic cookie
        // message type
        o.write(53); o.write(1); o.write(msgType);
        // client identifier: type 1 + MAC
        o.write(61); o.write(7); o.write(1); o.write(ourMac, 0, 6);
        // parameter request list
        o.write(55); o.write(4); o.write(1); o.write(3); o.write(6); o.write(15);
        if (hostname != null && hostname.length() > 0) {
            byte[] hb = hostname.getBytes();
            if (hb.length > 32) hb = java.util.Arrays.copyOf(hb, 32);
            o.write(12); o.write(hb.length); o.write(hb, 0, hb.length);
        }
        if (requestedIp != null) {
            o.write(50); o.write(4); o.write(requestedIp, 0, 4);
        }
        if (serverId != null) {
            o.write(54); o.write(4); o.write(serverId, 0, 4);
        }
        o.write(255);
        byte[] dhcp = o.toByteArray();
        byte[] ipZero = new byte[]{0, 0, 0, 0};
        byte[] ipBcast = new byte[]{(byte) 255, (byte) 255, (byte) 255, (byte) 255};
        byte[] ipUdp = ipv4Udp(ipZero, ipBcast, 68, 67, dhcp, true);
        return eth(BROADCAST, ourMac, ETH_IPV4, ipUdp);
    }

    /** Parse a DHCP reply (op=2) whose xid matches. */
    public static DhcpInfo parseDhcp(byte[] frame, int xidWanted) {
        if (frame.length < 42 + 240) return null;
        if (u16(frame, 12) != ETH_IPV4) return null;
        if ((frame[14] & 0xF0) != 0x40) return null;
        int ihl = (frame[14] & 0x0F) * 4;
        if (ihl < 20) return null;
        if ((frame[14 + 9] & 0xFF) != 17) return null;
        int udp = 14 + ihl;
        if (frame.length < udp + 8) return null;
        if (u16(frame, udp) != 67 || u16(frame, udp + 2) != 68) return null;
        int d = udp + 8;
        if (frame.length < d + 240) return null;
        if ((frame[d] & 0xFF) != 2) return null; // BOOTREPLY
        int xid = u32(frame, d + 4);
        if (xid != xidWanted) return null;
        DhcpInfo info = new DhcpInfo();
        info.yiaddr = java.util.Arrays.copyOfRange(frame, d + 16, d + 20);
        int o = d + 240;
        int end = frame.length;
        while (o < end) {
            int code = frame[o] & 0xFF;
            if (code == 0) {
                o++;
                continue;
            }
            if (code == 255) break;
            if (o + 2 > end) break;
            int optLen = frame[o + 1] & 0xFF;
            if (o + 2 + optLen > end) break;
            if (code == 53 && optLen >= 1) {
                info.msgType = frame[o + 2] & 0xFF;
            } else if (code == 1 && optLen == 4) {
                info.mask = java.util.Arrays.copyOfRange(frame, o + 2, o + 6);
            } else if (code == 3 && optLen >= 4) {
                info.router = java.util.Arrays.copyOfRange(frame, o + 2, o + 6);
            } else if (code == 6 && optLen >= 4) {
                for (int k = 0; k + 4 <= optLen; k += 4) {
                    info.dns.add(java.util.Arrays.copyOfRange(frame, o + 2 + k, o + 6 + k));
                }
            } else if (code == 54 && optLen == 4) {
                info.serverId = java.util.Arrays.copyOfRange(frame, o + 2, o + 6);
            } else if (code == 51 && optLen == 4) {
                info.leaseSeconds = u32(frame, o + 2);
            }
            o += 2 + optLen;
        }
        if (info.msgType == 0) return null;
        return info;
    }

    public static int prefixLength(byte[] mask) {
        if (mask == null || mask.length < 4) return 24;
        int bits = 0;
        for (int i = 0; i < 4; i++) {
            int v = mask[i] & 0xFF;
            for (int b = 7; b >= 0; b--) {
                if ((v & (1 << b)) != 0) bits++;
                else return bits;
            }
        }
        return bits;
    }
}
