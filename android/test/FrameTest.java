import com.vogtplus.toolbox.FrameUtil;

import java.io.ByteArrayOutputStream;

/** Desktop (JVM) sanity test for the Ethernet/ARP/DHCP helper used by the Android app. */
public class FrameTest {
    static byte[] mac = {0x02, 0, 0, 0, 0, 1};
    static byte[] serverMac = {0x00, (byte) 0xA0, (byte) 0xC6, 0, 0, 0x16};

    public static void main(String[] args) {
        // 1. ARP build + parse
        byte[] arp = FrameUtil.arp(FrameUtil.BROADCAST, mac, ip("10.1.2.3"), ip("10.1.2.1"), true);
        Object[] a = FrameUtil.parseArp(arp, arp.length);
        check(a != null, "ARP parse != null");
        check(((Integer) a[0]).intValue() == 1, "ARP op=request");
        check(java.util.Arrays.equals((byte[]) a[2], ip("10.1.2.3")), "ARP sender IP");
        check(java.util.Arrays.equals((byte[]) a[4], ip("10.1.2.1")), "ARP target IP");
        check(arp.length >= 60, "ARP frame padded");

        // 2. DHCP discover frame checksums
        byte[] disc = FrameUtil.dhcp(mac, 0x12345678, 1, null, null, "vogtplus");
        check(FrameUtil.u16(disc, 12) == 0x0800, "DHCP ethertype IPv4");
        int ihl = (disc[14] & 0x0F) * 4;
        check(ihl == 20, "IP IHL 20");
        check(FrameUtil.inetChecksum(disc, 14, 20) == 0, "IP header checksum valid");
        int udpOff = 14 + ihl;
        int udpLen = FrameUtil.u16(disc, udpOff + 4);
        byte[] ipZero = new byte[]{0, 0, 0, 0};
        byte[] ipBcast = new byte[]{(byte) 255, (byte) 255, (byte) 255, (byte) 255};
        check(udpChecksum(ipZero, ipBcast, disc, udpOff, udpLen) == 0, "DHCP UDP checksum valid");
        check(FrameUtil.u16(disc, udpOff) == 68 && FrameUtil.u16(disc, udpOff + 2) == 67, "DHCP ports 68->67");
        check((disc[udpOff + 8] & 0xFF) == 1, "DHCP op=BOOTREQUEST");
        int d = udpOff + 8;
        check((disc[d + 236] & 0xFF) == 99, "DHCP magic cookie at offset 236");
        check((disc[d + 240] & 0xFF) == 53, "first DHCP option at offset 240");

        // 3. DHCP reply parse
        byte[] reply = buildReply(0x12345678);
        FrameUtil.DhcpInfo info = FrameUtil.parseDhcp(reply, 0x12345678);
        check(info != null, "DHCP parse != null");
        if (info != null) {
            check(info.msgType == 5, "DHCP msgType=ACK, got " + info.msgType);
            check(FrameUtil.ip(info.yiaddr).equals("192.168.9.100"), "DHCP yiaddr=" + FrameUtil.ip(info.yiaddr));
            check(info.mask != null && FrameUtil.ip(info.mask).equals("255.255.255.0"), "DHCP mask");
            check(info.router != null && FrameUtil.ip(info.router).equals("192.168.9.1"), "DHCP router");
            check(info.serverId != null && FrameUtil.ip(info.serverId).equals("192.168.9.1"), "DHCP server id");
            check(info.dns.size() == 2 && FrameUtil.ip(info.dns.get(0)).equals("192.168.9.1")
                    && FrameUtil.ip(info.dns.get(1)).equals("8.8.8.8"), "DHCP dns list");
            check(info.leaseSeconds == 7200, "DHCP lease");
            check(FrameUtil.prefixLength(info.mask) == 24, "prefixLength(/24)");
        }
        check(FrameUtil.prefixLength(ip("255.255.240.0")) == 20, "prefixLength(/20)");

        System.out.println(failures == 0 ? "ALL TESTS PASSED" : failures + " TEST(S) FAILED");
        if (failures != 0) System.exit(1);
    }

    static void check(boolean ok, String name) {
        if (!ok) {
            System.out.println("FAIL: " + name);
            failures++;
        } else {
            System.out.println("ok: " + name);
        }
    }

    static int failures = 0;

    static byte[] ip(String s) {
        return FrameUtil.ip(s);
    }

    static byte[] buildReply(int xid) {
        ByteArrayOutputStream o = new ByteArrayOutputStream();
        o.write(2);           // BOOTREPLY
        o.write(1); o.write(6); o.write(0);
        o.write((xid >> 24) & 0xFF); o.write((xid >> 16) & 0xFF);
        o.write((xid >> 8) & 0xFF); o.write(xid & 0xFF);
        o.write(0); o.write(0);
        o.write(0x80); o.write(0x00);
        o.write(new byte[]{0, 0, 0, 0}, 0, 4); // ciaddr
        o.write(new byte[]{(byte) 192, (byte) 168, 9, 100}, 0, 4); // yiaddr
        o.write(new byte[]{0, 0, 0, 0}, 0, 4); // siaddr
        o.write(new byte[]{0, 0, 0, 0}, 0, 4); // giaddr
        o.write(new byte[]{0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0}, 0, 16);
        for (int i = 0; i < 192; i++) o.write(0);
        o.write(99); o.write(130); o.write(83); o.write(99);
        o.write(53); o.write(1); o.write(5); // ACK
        o.write(1); o.write(4); o.write(new byte[]{(byte) 255, (byte) 255, (byte) 255, 0}, 0, 4);
        o.write(3); o.write(4); o.write(new byte[]{(byte) 192, (byte) 168, 9, 1}, 0, 4);
        o.write(6); o.write(8); o.write(new byte[]{(byte) 192, (byte) 168, 9, 1, 8, 8, 8, 8}, 0, 8);
        o.write(54); o.write(4); o.write(new byte[]{(byte) 192, (byte) 168, 9, 1}, 0, 4);
        o.write(51); o.write(4); o.write(0); o.write(0); o.write(0x1C); o.write(0x20); // 7200
        o.write(255);
        byte[] dhcp = o.toByteArray();
        byte[] ipBcast = new byte[]{(byte) 255, (byte) 255, (byte) 255, (byte) 255};
        byte[] ipServer = new byte[]{(byte) 192, (byte) 168, 9, 1};
        byte[] ipUdp = FrameUtil.ipv4Udp(ipServer, ipBcast, 67, 68, dhcp, true);
        // padding to the minimum Ethernet frame
        return FrameUtil.eth(FrameUtil.BROADCAST, serverMac, 0x0800, ipUdp);
    }

    static int udpChecksum(byte[] srcIp, byte[] dstIp, byte[] frame, int udpOff, int udpLen) {
        int sum = 0;
        for (int i = 0; i < 4; i += 2) sum += ((srcIp[i] & 0xFF) << 8) | (srcIp[i + 1] & 0xFF);
        for (int i = 0; i < 4; i += 2) sum += ((dstIp[i] & 0xFF) << 8) | (dstIp[i + 1] & 0xFF);
        sum += 17;
        sum += udpLen;
        for (int i = 0; i < udpLen; i += 2) {
            int hi = frame[udpOff + i] & 0xFF;
            int lo = (i + 1 < udpLen) ? (frame[udpOff + i + 1] & 0xFF) : 0;
            sum += (hi << 8) | lo;
        }
        while ((sum >> 16) != 0) sum = (sum & 0xFFFF) + (sum >> 16);
        return (~sum) & 0xFFFF;
    }
}
