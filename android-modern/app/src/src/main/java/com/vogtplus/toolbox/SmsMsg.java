package com.vogtplus.toolbox;

/** One SMS from the module's +CMGL listing. */
public class SmsMsg {
    public int index;
    public String stat = "";
    public String sender = "";
    public String date = "";
    public String body = "";

    public boolean unread() {
        return stat != null && stat.toUpperCase(java.util.Locale.US).contains("UNREAD");
    }

    public String statusLabel() {
        String s = stat == null ? "" : stat.toUpperCase(java.util.Locale.US);
        if (s.contains("UNREAD")) return "未读";
        if (s.contains("UNSENT")) return "待发";
        if (s.contains("SENT")) return "已发";
        return "已读";
    }
}
