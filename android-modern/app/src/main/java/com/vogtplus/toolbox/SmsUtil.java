package com.vogtplus.toolbox;

import java.nio.charset.Charset;
import java.util.ArrayList;
import java.util.List;
import java.util.Locale;
import java.util.regex.Matcher;
import java.util.regex.Pattern;

/**
 * SMS AT helpers shared by the Android classic and CE apps.
 * Reading uses text mode (AT+CMGF=1 + AT+CMGL="ALL"); sending uses PDU mode (UCS2).
 * No Android APIs are used here (minSdk 14 / Java 6 style).
 */
public class SmsUtil {
    private static final Charset UTF16BE = Charset.forName("UTF-16BE");
    private static final Pattern CMGL = Pattern.compile(
            "^\\+CMGL:\\s*(\\d+),\"([^\"]*)\",\"([^\"]*)\",[^,]*,\"(.*)\"\\s*$");
    private static final Pattern CNUM = Pattern.compile(
            "\\+CNUM:\\s*\"[^\"]*\",\"([^\"]*)\"");
    private static final Pattern CPMS = Pattern.compile(
            "\\+CPMS:\\s*\"([^\"]*)\",(\\d+),(\\d+)");
    private static final Pattern HEX = Pattern.compile("^[0-9A-Fa-f]+$");

    public static String toUcs2Hex(String s) {
        byte[] b = (s == null ? "" : s).getBytes(UTF16BE);
        StringBuilder sb = new StringBuilder(b.length * 2);
        for (int i = 0; i < b.length; i++) {
            sb.append(hex2(b[i] & 0xFF));
        }
        return sb.toString();
    }

    private static String hex2(int v) {
        String s = Integer.toHexString(v & 0xFF).toUpperCase(Locale.US);
        return s.length() == 1 ? "0" + s : s;
    }

    private static String bcdDigits(String digits) {
        StringBuilder sb = new StringBuilder();
        for (int i = 0; i < digits.length(); i += 2) {
            char a = digits.charAt(i);
            char b = (i + 1 < digits.length()) ? digits.charAt(i + 1) : 'F';
            sb.append(b).append(a);
        }
        return sb.toString().toUpperCase(Locale.US);
    }

    /**
     * Build an SMS-SUBMIT PDU (UCS2, SMSC omitted = module default SMSC).
     *
     * @throws IllegalArgumentException if the number or text is invalid/too long
     */
    public static String buildPdu(String number, String text) {
        String raw = number == null ? "" : number.trim();
        if (raw.length() == 0) throw new IllegalArgumentException("号码为空");
        boolean intl = raw.startsWith("+");
        StringBuilder digits = new StringBuilder();
        for (int i = 0; i < raw.length(); i++) {
            char ch = raw.charAt(i);
            if (ch >= '0' && ch <= '9') digits.append(ch);
        }
        if (digits.length() == 0) throw new IllegalArgumentException("号码格式错误（只能包含数字和开头的 +）");
        if (digits.length() > 20) throw new IllegalArgumentException("号码超过 20 位");
        if (text == null) text = "";
        int ucsBytes = text.getBytes(UTF16BE).length;
        if (ucsBytes > 140) throw new IllegalArgumentException("短信内容超过 70 字（暂不支持长短信）");
        String ud = toUcs2Hex(text);
        String da = bcdDigits(digits.toString());
        String toa = intl ? "91" : "81";
        String tpdu = "01" + "00" + hex2(digits.length()) + toa + da + "00" + "08"
                + hex2(ucsBytes) + ud;
        return "00" + tpdu;
    }

    public static String pduLength(String pdu) {
        return Integer.toString((pdu.length() / 2) - 1);
    }

    public static List<SmsMsg> parseCmgl(String resp) {
        List<SmsMsg> list = new ArrayList<SmsMsg>();
        if (resp == null || resp.length() == 0) return list;
        String[] lines = resp.replace("\r", "").split("\n", -1);
        SmsMsg cur = null;
        StringBuilder body = new StringBuilder();
        for (int i = 0; i < lines.length; i++) {
            String line = lines[i].trim();
            if (line.startsWith("+CMGL:")) {
                if (cur != null) {
                    cur.body = decodeBody(body.toString().trim());
                    list.add(cur);
                    cur = null;
                    body.setLength(0);
                }
                Matcher m = CMGL.matcher(line);
                if (m.matches()) {
                    cur = new SmsMsg();
                    cur.index = Integer.parseInt(m.group(1));
                    cur.stat = m.group(2);
                    cur.sender = m.group(3);
                    cur.date = m.group(4);
                }
            } else if (cur != null) {
                if (line.length() == 0 || line.equals("OK") || line.startsWith("ERROR")
                        || line.startsWith("+CMS") || line.startsWith("+CME")) continue;
                body.append(line).append('\n');
            }
        }
        if (cur != null) {
            cur.body = decodeBody(body.toString().trim());
            list.add(cur);
        }
        return list;
    }

    public static String decodeBody(String raw) {
        if (raw == null || raw.length() == 0) return "";
        String t = raw.trim();
        if (t.length() >= 4 && t.length() % 4 == 0 && HEX.matcher(t).matches()) {
            try {
                byte[] b = new byte[t.length() / 2];
                for (int i = 0; i < b.length; i++) {
                    b[i] = (byte) Integer.parseInt(t.substring(i * 2, i * 2 + 2), 16);
                }
                String s = new String(b, UTF16BE);
                if (looksText(s)) return s;
            } catch (Throwable ignored) {
            }
        }
        return raw;
    }

    private static boolean looksText(String s) {
        if (s.length() == 0) return false;
        for (int i = 0; i < s.length(); i++) {
            char c = s.charAt(i);
            if (c == '\r' || c == '\n' || c == '\t') continue;
            if (c >= 0x20 && c <= 0x7E) continue;
            if (c >= 0xA0 && c <= 0xFF) continue;
            if (c >= 0x2000 && c <= 0x206F) continue;
            if (c >= 0x3000 && c <= 0x303F) continue;
            if (c >= 0x4E00 && c <= 0x9FFF) continue;
            if (c >= 0xD800 && c <= 0xDFFF) continue;
            if (c >= 0xFF00 && c <= 0xFFEF) continue;
            if (c == 0xFFFD) continue;
            return false;
        }
        return true;
    }

    public static String parseCnum(String resp) {
        if (resp == null) return "";
        Matcher m = CNUM.matcher(resp);
        return m.find() ? m.group(1).trim() : "";
    }

    public static String parseCpms(String resp) {
        if (resp == null) return "";
        Matcher m = CPMS.matcher(resp);
        if (!m.find()) return "";
        return m.group(1) + " " + m.group(2) + "/" + m.group(3);
    }
}
