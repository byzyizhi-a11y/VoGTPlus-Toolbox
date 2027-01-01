import com.vogtplus.toolbox.SmsMsg;
import com.vogtplus.toolbox.SmsUtil;

import java.util.List;

public class SmsUtilTest {
    public static void main(String[] args) {
        int fail = 0;
        String pdu = SmsUtil.buildPdu("+8615068058242", "VoGT CE test");
        String expected = "0001000D91685160088542F20008180056006F0047005400200043004500200074006500730074";
        if (!pdu.equals(expected)) {
            System.out.println("FAIL pdu=" + pdu);
            fail++;
        } else {
            System.out.println("ok pdu " + pdu + " len=" + SmsUtil.pduLength(pdu));
        }
        if (!SmsUtil.pduLength(pdu).equals("38")) { System.out.println("FAIL len"); fail++; }

        String resp = "\r\n+CMGL: 1,\"REC READ\",\"10086\",,\"27/01/01,01:37:35+32\"\r\n"
                + "0056006F0047005400200043004500200074006500730074\r\n\r\n"
                + "+CMGL: 2,\"REC UNREAD\",\"+8615068058242\",,\"27/01/01,17:08:28+32\"\r\n"
                + "4F60597D\r\n\r\nOK\r\n";
        List<SmsMsg> list = SmsUtil.parseCmgl(resp);
        if (list.size() != 2) { System.out.println("FAIL count=" + list.size()); fail++; }
        else {
            System.out.println("ok count=2");
            if (!list.get(0).body.equals("VoGT CE test")) { System.out.println("FAIL body0=" + list.get(0).body); fail++; }
            if (!list.get(1).body.equals("你好")) { System.out.println("FAIL body1=" + list.get(1).body); fail++; }
            if (!list.get(1).unread()) { System.out.println("FAIL unread"); fail++; }
            if (list.get(1).index != 2 || !list.get(1).sender.equals("+8615068058242")) { System.out.println("FAIL meta"); fail++; }
        }
        if (!SmsUtil.parseCnum("+CNUM: \"My Number\",\"+8615068058242\",145").equals("+8615068058242")) {
            System.out.println("FAIL cnum"); fail++;
        }
        if (!SmsUtil.parseCpms("+CPMS: \"ME\",29,90,\"ME\",29,90,\"ME\",29,90").equals("ME 29/90")) {
            System.out.println("FAIL cpms"); fail++;
        }
        try {
            SmsUtil.buildPdu("123", "12345678901234567890123456789012345678901234567890123456789012345678901");
            System.out.println("FAIL too long not rejected"); fail++;
        } catch (IllegalArgumentException e) {
            System.out.println("ok too-long rejected: " + e.getMessage());
        }
        System.out.println(fail == 0 ? "ALL PASSED" : fail + " FAILED");
    }
}
