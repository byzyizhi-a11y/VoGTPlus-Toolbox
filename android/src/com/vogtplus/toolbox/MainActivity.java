package com.vogtplus.toolbox;

import android.app.Activity;
import android.app.AlertDialog;
import android.content.BroadcastReceiver;
import android.content.Context;
import android.content.DialogInterface;
import android.content.Intent;
import android.content.IntentFilter;
import android.hardware.usb.UsbDevice;
import android.hardware.usb.UsbManager;
import android.net.VpnService;
import android.os.Build;
import android.os.Bundle;
import android.os.Handler;
import android.view.View;
import android.widget.Button;
import android.widget.EditText;
import android.widget.TextView;

import java.util.Locale;
import java.util.regex.Matcher;
import java.util.regex.Pattern;

/**
 * VoGT+ Toolbox for Android 4.0+ (API 14).
 * AT control over USB Host API, SIM switch, network diagnostics, APN/GTRNDIS dial,
 * user-space CDC-ECM internet via VpnService, Wi-Fi hotspot helper.
 */
public class MainActivity extends Activity {
    private static final String ACTION_USB_PERM = "com.vogtplus.toolbox.action.USB_PERM";
    private static final int REQ_VPN = 100;

    private UsbManager usb;
    private volatile AtUsb at;
    private volatile UsbDevice device;
    private final Handler ui = new Handler();
    private final java.util.concurrent.ExecutorService exec =
            java.util.concurrent.Executors.newSingleThreadExecutor();

    private TextView statusView, deviceInfoView, simInfoView, diagInfoView,
            netInfoView, ecmInfoView, hotspotInfoView, atOutView, logView;
    private TextView smsInfoView, smsListView;
    private EditText apnEdit, atCmdEdit;
    private EditText smsIndexEdit, smsToEdit, smsBodyEdit;

    private BroadcastReceiver usbRx;
    private int reconnectTries;
    private Runnable reconnectTask;

    @Override
    protected void onCreate(Bundle savedInstanceState) {
        super.onCreate(savedInstanceState);
        try {
            if (getActionBar() != null) getActionBar().hide();
        } catch (Throwable ignored) {
        }
        setContentView(R.layout.activity_main);

        statusView = (TextView) findViewById(R.id.status);
        deviceInfoView = (TextView) findViewById(R.id.deviceInfo);
        simInfoView = (TextView) findViewById(R.id.simInfo);
        diagInfoView = (TextView) findViewById(R.id.diagInfo);
        netInfoView = (TextView) findViewById(R.id.netInfo);
        ecmInfoView = (TextView) findViewById(R.id.ecmInfo);
        hotspotInfoView = (TextView) findViewById(R.id.hotspotInfo);
        atOutView = (TextView) findViewById(R.id.atOut);
        logView = (TextView) findViewById(R.id.log);
        apnEdit = (EditText) findViewById(R.id.apn);
        atCmdEdit = (EditText) findViewById(R.id.atCmd);
        smsInfoView = (TextView) findViewById(R.id.smsInfo);
        smsListView = (TextView) findViewById(R.id.smsList);
        smsIndexEdit = (EditText) findViewById(R.id.smsIndex);
        smsToEdit = (EditText) findViewById(R.id.smsTo);
        smsBodyEdit = (EditText) findViewById(R.id.smsBody);

        usb = (UsbManager) getSystemService(Context.USB_SERVICE);

        AppLog.setSink(new AppLog.Sink() {
            public void onLog(final String line) {
                runOnUiThread(new Runnable() {
                    public void run() {
                        if (logView != null) logView.append(line + "\n");
                    }
                });
            }
        });

        usbRx = new BroadcastReceiver() {
            public void onReceive(Context context, Intent intent) {
                String action = intent.getAction();
                if (ACTION_USB_PERM.equals(action)) {
                    boolean granted = intent.getBooleanExtra(UsbManager.EXTRA_PERMISSION_GRANTED, false);
                    AppLog.d("USB 权限: " + (granted ? "已授予" : "被拒绝"));
                    if (granted) doConnect();
                } else if (UsbManager.ACTION_USB_DEVICE_ATTACHED.equals(action)) {
                    AppLog.d("检测到 USB 设备插入");
                    refreshStatus();
                } else if (UsbManager.ACTION_USB_DEVICE_DETACHED.equals(action)) {
                    AppLog.d("USB 设备已拔出");
                    refreshStatus();
                }
            }
        };
        IntentFilter f = new IntentFilter();
        f.addAction(ACTION_USB_PERM);
        f.addAction(UsbManager.ACTION_USB_DEVICE_ATTACHED);
        f.addAction(UsbManager.ACTION_USB_DEVICE_DETACHED);
        registerReceiver(usbRx, f);

        ((Button) findViewById(R.id.btnConnect)).setOnClickListener(new View.OnClickListener() {
            public void onClick(View v) {
                connectClick();
            }
        });
        ((Button) findViewById(R.id.btnAbout)).setOnClickListener(new View.OnClickListener() {
            public void onClick(View v) {
                startActivity(new Intent(MainActivity.this, AboutActivity.class));
            }
        });
        ((Button) findViewById(R.id.btnRefresh)).setOnClickListener(new View.OnClickListener() {
            public void onClick(View v) {
                refreshStatus();
                if (at != null && at.isOpen()) {
                    runBg(new Runnable() {
                        public void run() {
                            readInfoBlocking();
                            readSimBlocking();
                            readNetBlocking();
                        }
                    });
                }
            }
        });
        ((Button) findViewById(R.id.btnUsb30)).setOnClickListener(new View.OnClickListener() {
            public void onClick(View v) {
                confirmMode(30);
            }
        });
        ((Button) findViewById(R.id.btnUsb31)).setOnClickListener(new View.OnClickListener() {
            public void onClick(View v) {
                confirmMode(31);
            }
        });
        ((Button) findViewById(R.id.btnSim0)).setOnClickListener(new View.OnClickListener() {
            public void onClick(View v) {
                switchSim(0);
            }
        });
        ((Button) findViewById(R.id.btnSim1)).setOnClickListener(new View.OnClickListener() {
            public void onClick(View v) {
                switchSim(1);
            }
        });
        ((Button) findViewById(R.id.btnDiag)).setOnClickListener(new View.OnClickListener() {
            public void onClick(View v) {
                runDiag();
            }
        });
        ((Button) findViewById(R.id.btnDial)).setOnClickListener(new View.OnClickListener() {
            public void onClick(View v) {
                dialClick();
            }
        });
        ((Button) findViewById(R.id.btnHangup)).setOnClickListener(new View.OnClickListener() {
            public void onClick(View v) {
                hangupClick();
            }
        });
        ((Button) findViewById(R.id.btnEcmStart)).setOnClickListener(new View.OnClickListener() {
            public void onClick(View v) {
                startEcmClick();
            }
        });
        ((Button) findViewById(R.id.btnEcmStop)).setOnClickListener(new View.OnClickListener() {
            public void onClick(View v) {
                stopEcm();
            }
        });
        ((Button) findViewById(R.id.btnHotspotOn)).setOnClickListener(new View.OnClickListener() {
            public void onClick(View v) {
                hotspotClick(true);
            }
        });
        ((Button) findViewById(R.id.btnHotspotOff)).setOnClickListener(new View.OnClickListener() {
            public void onClick(View v) {
                hotspotClick(false);
            }
        });
        ((Button) findViewById(R.id.btnHotspotSet)).setOnClickListener(new View.OnClickListener() {
            public void onClick(View v) {
                HotspotHelper.openSettings(MainActivity.this);
            }
        });
        ((Button) findViewById(R.id.btnAtSend)).setOnClickListener(new View.OnClickListener() {
            public void onClick(View v) {
                sendAtClick();
            }
        });
        ((Button) findViewById(R.id.btnClear)).setOnClickListener(new View.OnClickListener() {
            public void onClick(View v) {
                logView.setText("");
            }
        });
        ((Button) findViewById(R.id.btnSmsRefresh)).setOnClickListener(new View.OnClickListener() {
            public void onClick(View v) {
                refreshSms();
            }
        });
        ((Button) findViewById(R.id.btnSmsDel)).setOnClickListener(new View.OnClickListener() {
            public void onClick(View v) {
                deleteSms();
            }
        });
        ((Button) findViewById(R.id.btnSmsSend)).setOnClickListener(new View.OnClickListener() {
            public void onClick(View v) {
                sendSms();
            }
        });

        refreshStatus();
        refreshHotspot();
    }

    @Override
    protected void onDestroy() {
        AppLog.setSink(null);
        try {
            if (usbRx != null) unregisterReceiver(usbRx);
        } catch (Throwable ignored) {
        }
        if (reconnectTask != null) ui.removeCallbacks(reconnectTask);
        AtUsb a = at;
        at = null;
        if (a != null) a.close();
        exec.shutdownNow();
        super.onDestroy();
    }

    @Override
    protected void onActivityResult(int requestCode, int resultCode, Intent data) {
        super.onActivityResult(requestCode, resultCode, data);
        if (requestCode == REQ_VPN) {
            if (resultCode == RESULT_OK) beginEcm();
            else AppLog.d("VPN 授权被拒绝");
        }
    }

    // ------------------------------------------------------------ threading/log
    private void runBg(final Runnable r) {
        try {
            exec.execute(new Runnable() {
                public void run() {
                    try {
                        r.run();
                    } catch (Throwable t) {
                        AppLog.d("任务错误: " + t);
                    }
                }
            });
        } catch (Throwable t) {
            AppLog.d("提交任务失败: " + t);
        }
    }

    private void setText(final TextView v, final String s) {
        runOnUiThread(new Runnable() {
            public void run() {
                if (v != null) v.setText(s);
            }
        });
    }

    private void setStatus(final String s) {
        setText(statusView, s);
    }

    // ------------------------------------------------------------ USB
    private void connectClick() {
        UsbDevice d = AtUsb.findDevice(usb);
        if (d == null) {
            AppLog.d("未发现模块 (VID_2CA3 PID_4009)");
            refreshStatus();
            return;
        }
        device = d;
        if (!usb.hasPermission(d)) {
            requestUsbPermission(d);
        } else {
            doConnect();
        }
    }

    private void requestUsbPermission(UsbDevice d) {
        try {
            android.app.PendingIntent pi = android.app.PendingIntent.getBroadcast(this, 0,
                    new Intent(ACTION_USB_PERM).setPackage(getPackageName()), 0);
            usb.requestPermission(d, pi);
            AppLog.d("已请求 USB 设备权限（请在弹窗中允许）");
        } catch (Throwable t) {
            AppLog.d("请求 USB 权限失败: " + t);
        }
    }

    private void doConnect() {
        runBg(new Runnable() {
            public void run() {
                connectBlocking();
            }
        });
    }

    private void closeModule() {
        final AtUsb a = at;
        at = null;
        if (a != null) {
            runBg(new Runnable() {
                public void run() {
                    a.close();
                }
            });
        }
    }

    private void connectBlocking() {
        UsbDevice d = device != null ? device : AtUsb.findDevice(usb);
        if (d == null) {
            AppLog.d("未发现模块");
            return;
        }
        device = d;
        AtUsb a = new AtUsb();
        if (!a.open(usb, d)) {
            setStatus("打开 AT 接口失败");
            AppLog.d("打开 AT 接口失败");
            return;
        }
        boolean wk = a.wake();
        AppLog.d("AT 唤醒: " + (wk ? "OK" : "未收到 OK"));
        at = a;
        setStatus("已连接 AT");
        readInfoBlocking();
        readSimBlocking();
        readNetBlocking();
    }

    private void scheduleReconnect() {
        closeModule();
        if (reconnectTask != null) ui.removeCallbacks(reconnectTask);
        reconnectTries = 0;
        final Runnable task = new Runnable() {
            public void run() {
                reconnectTries++;
                UsbDevice d = AtUsb.findDevice(usb);
                if (d == null) {
                    if (reconnectTries < 25) ui.postDelayed(this, 1000);
                    else AppLog.d("等待模块重新枚举超时");
                    return;
                }
                device = d;
                if (!usb.hasPermission(d)) {
                    requestUsbPermission(d);
                    return;
                }
                doConnect();
            }
        };
        reconnectTask = task;
        ui.postDelayed(task, 2800);
    }

    private void refreshStatus() {
        UsbDevice d = AtUsb.findDevice(usb);
        String s;
        if (at != null && at.isOpen()) {
            s = "已连接 AT";
        } else if (d == null) {
            s = "未发现模块（VID_2CA3 PID_4009）";
        } else if (!usb.hasPermission(d)) {
            s = "发现模块：未授权 USB，点“连接模块”";
        } else {
            s = "发现模块：点“连接模块”";
        }
        setStatus(s);
    }

    private boolean checkAt() {
        if (at == null || !at.isOpen()) {
            AppLog.d("请先连接模块");
            return false;
        }
        return true;
    }

    // ------------------------------------------------------------ AT info
    private void readInfoBlocking() {
        AtUsb a = at;
        if (a == null) return;
        String ati = a.send("ATI", 1500);
        String mode = rx(a.send("AT+GTUSBMODE?", 1000), "\\+GTUSBMODE:\\s*(\\d+)");
        String cpin = rx(a.send("AT+CPIN?", 1000), "\\+CPIN:\\s*([^\\r\\n]+)");
        String slot = rx(a.send("AT+GTSWITCHSIM?", 1000), "\\+GTSWITCHSIM:\\s*(\\d+)");
        String csq = rx(a.send("AT+CSQ", 800), "\\+CSQ:\\s*([^\\r\\n]+)");
        String cops = rx(a.send("AT+COPS?", 1000), "\\+COPS:\\s*([^\\r\\n]+)");
        String cereg = rx(a.send("AT+CEREG?", 1000), "\\+CEREG:\\s*([^\\r\\n]+)");
        String rndis = rx(a.send("AT+GTRNDIS?", 1000), "\\+GTRNDIS:\\s*([^\\r\\n]+)");
        String adb = rx(a.send("AT+ADBEN?", 800), "\\+ADBEN:\\s*(\\d)");
        StringBuilder sb = new StringBuilder();
        sb.append("USB模式: ").append(mode).append(" | 卡槽: ").append(slot)
                .append(" | SIM: ").append(cpin).append("\n");
        sb.append("信号(CSQ): ").append(csq).append("\n");
        sb.append("注册(CEREG): ").append(cereg).append("\n");
        sb.append("运营商: ").append(cops).append("\n");
        sb.append("GTRNDIS: ").append(rndis).append(" | ADB: ").append(adb).append("\n");
        sb.append("ATI: ").append(ati.trim());
        setText(deviceInfoView, sb.toString());
    }

    private void readSimBlocking() {
        AtUsb a = at;
        if (a == null) return;
        String slot = rx(a.send("AT+GTSWITCHSIM?", 1000), "\\+GTSWITCHSIM:\\s*(\\d+)");
        String cpin = rx(a.send("AT+CPIN?", 1000), "\\+CPIN:\\s*([^\\r\\n]+)");
        String ccid = rx(a.send("AT+CCID", 1000), "\\+CCID:\\s*([^\\r\\n ]+)");
        String dual = rx(a.send("AT+GTDUALSIM?", 1000), "\\+GTDUALSIM:\\s*([^\\r\\n]+)");
        String stat = rx(a.send("AT$QCSIMSTAT?", 1000), "\\$QCSIMSTAT:\\s*([^\\r\\n]+)");
        StringBuilder sb = new StringBuilder();
        sb.append("当前卡槽: ").append(slot).append(" (0=物理卡 / 1=内置卡)\n");
        sb.append("CPIN: ").append(cpin).append("\n");
        sb.append("ICCID: ").append(ccid).append("\n");
        sb.append("GTDUALSIM: ").append(dual).append("\n");
        sb.append("QCSIMSTAT: ").append(stat);
        setText(simInfoView, sb.toString());
    }

    private void readNetBlocking() {
        AtUsb a = at;
        if (a == null) return;
        String rndis = rx(a.send("AT+GTRNDIS?", 1000), "\\+GTRNDIS:\\s*([^\\r\\n]+)");
        String act = rx(a.send("AT+CGACT?", 1000), "\\+CGACT:\\s*([^\\r\\n]+)");
        String addr = rx(a.send("AT+CGPADDR", 1000), "\\+CGPADDR:\\s*([^\\r\\n]+)");
        StringBuilder sb = new StringBuilder();
        sb.append("GTRNDIS: ").append(rndis).append("\n");
        sb.append("CGACT: ").append(act).append("\n");
        sb.append("CGPADDR: ").append(addr);
        setText(netInfoView, sb.toString());
    }

    // ------------------------------------------------------------ buttons
    private void confirmMode(final int mode) {
        if (!checkAt()) return;
        new AlertDialog.Builder(this)
                .setTitle("切换 USB 模式")
                .setMessage("切换到 USB 模式 " + mode + "？\n\n模块会重新枚举 USB，几秒后自动重连"
                        + (mode == 31 ? "。\nECM 上网需要模式 31。" : "。"))
                .setPositiveButton("切换", new DialogInterface.OnClickListener() {
                    public void onClick(DialogInterface d, int w) {
                        switchMode(mode);
                    }
                })
                .setNegativeButton("取消", null)
                .show();
    }

    private void switchMode(final int mode) {
        runBg(new Runnable() {
            public void run() {
                AtUsb a = at;
                if (a == null) return;
                String r = a.send("AT+GTUSBMODE=" + mode, 1500);
                AppLog.d("AT+GTUSBMODE=" + mode + " -> " + firstLine(r));
                runOnUiThread(new Runnable() {
                    public void run() {
                        stopService(new Intent(MainActivity.this, EcmVpnService.class));
                        scheduleReconnect();
                    }
                });
            }
        });
    }

    private void switchSim(final int slot) {
        if (!checkAt()) return;
        runBg(new Runnable() {
            public void run() {
                AtUsb a = at;
                if (a == null) return;
                String r = a.send("AT+GTSWITCHSIM=" + slot, 1500);
                AppLog.d("AT+GTSWITCHSIM=" + slot + " -> " + firstLine(r));
                for (int i = 0; i < 15 && at != null; i++) {
                    try {
                        Thread.sleep(2000);
                    } catch (InterruptedException e) {
                        break;
                    }
                    String c = a.send("AT+CPIN?", 1000);
                    String s = rx(c, "\\+CPIN:\\s*([^\\r\\n]+)");
                    if (s.length() > 0) AppLog.d("SIM: " + s);
                    if (s.toUpperCase(Locale.US).contains("READY")) {
                        readSimBlocking();
                        readInfoBlocking();
                        break;
                    }
                }
            }
        });
    }

    private void runDiag() {
        if (!checkAt()) return;
        runBg(new Runnable() {
            public void run() {
                AtUsb a = at;
                if (a == null) return;
                String g = a.send("AT+GTCCINFO?", 1500);
                String csq = rx(a.send("AT+CSQ", 800), "\\+CSQ:\\s*([^\\r\\n]+)");
                String cops = rx(a.send("AT+COPS?", 1000), "\\+COPS:\\s*([^\\r\\n]+)");
                String cereg = rx(a.send("AT+CEREG?", 1000), "\\+CEREG:\\s*([^\\r\\n]+)");
                String creg = rx(a.send("AT+CREG?", 1000), "\\+CREG:\\s*([^\\r\\n]+)");
                String gtrat = rx(a.send("AT+GTRAT?", 800), "\\+GTRAT:\\s*([^\\r\\n]+)");
                String text = parseGtccinfo(g)
                        + "\nCSQ: " + csq + "\nCOPS: " + cops
                        + "\nCEREG: " + cereg + "\nCREG: " + creg + "\nGTRAT: " + gtrat;
                setText(diagInfoView, text);
            }
        });
    }

    private void dialClick() {
        if (!checkAt()) return;
        final String apn = apnEdit.getText().toString().trim();
        runBg(new Runnable() {
            public void run() {
                dialBlocking(apn.length() == 0 ? "cmnet" : apn);
                readNetBlocking();
            }
        });
    }

    private void hangupClick() {
        if (!checkAt()) return;
        runBg(new Runnable() {
            public void run() {
                AtUsb a = at;
                if (a == null) return;
                String r1 = a.send("AT+GTRNDIS=1,0", 3000);
                AppLog.d("GTRNDIS=1,0 -> " + firstLine(r1));
                String r2 = a.send("AT+CGACT=0,1", 3000);
                AppLog.d("CGACT=0,1 -> " + firstLine(r2));
                readNetBlocking();
            }
        });
    }

    private void dialBlocking(String apn) {
        AtUsb a = at;
        if (a == null) return;
        String r1 = a.send("AT+CGDCONT=1,\"IP\",\"" + apn + "\"", 1500);
        AppLog.d("CGDCONT(" + apn + ") -> " + firstLine(r1));
        String r2 = a.send("AT+CGACT=1,1", 5000);
        AppLog.d("CGACT=1,1 -> " + firstLine(r2));
        String r3 = a.send("AT+GTRNDIS=1,1", 5000);
        AppLog.d("GTRNDIS=1,1 -> " + firstLine(r3));
    }

    private void startEcmClick() {
        if (!checkAt()) return;
        Intent consent;
        try {
            consent = VpnService.prepare(this);
        } catch (Throwable t) {
            AppLog.d("VPN prepare 失败: " + t);
            return;
        }
        if (consent != null) {
            startActivityForResult(consent, REQ_VPN);
        } else {
            beginEcm();
        }
    }

    private void beginEcm() {
        runBg(new Runnable() {
            public void run() {
                AtUsb a = at;
                if (a == null) {
                    AppLog.d("请先连接模块");
                    return;
                }
                String mode = rx(a.send("AT+GTUSBMODE?", 1000), "\\+GTUSBMODE:\\s*(\\d+)");
                if (!"31".equals(mode)) {
                    AppLog.d("当前 USB 模式=" + mode + "，请先点“ECM 模式 31”并重连后再试");
                    return;
                }
                String apn = apnEdit.getText().toString().trim();
                dialBlocking(apn.length() == 0 ? "cmnet" : apn);
                runOnUiThread(new Runnable() {
                    public void run() {
                        startService(new Intent(MainActivity.this, EcmVpnService.class)
                                .setAction(EcmVpnService.ACTION_START));
                        setText(ecmInfoView, "已启动，正在 DHCP 获取地址…");
                    }
                });
            }
        });
    }

    private void stopEcm() {
        stopService(new Intent(this, EcmVpnService.class));
        setText(ecmInfoView, "已停止");
        AppLog.d("已停止 ECM 上网");
    }

    private void sendAtClick() {
        if (!checkAt()) return;
        final String cmd = atCmdEdit.getText().toString().trim();
        if (cmd.length() == 0) return;
        runBg(new Runnable() {
            public void run() {
                AtUsb a = at;
                if (a == null) return;
                String r = a.send(cmd, 2000);
                setText(atOutView, "> " + cmd + "\n" + r.trim());
            }
        });
    }

    // ------------------------------------------------------------ SMS
    private void refreshSms() {
        if (!checkAt()) return;
        runBg(new Runnable() {
            public void run() {
                readSmsBlocking();
            }
        });
    }

    private void readSmsBlocking() {
        AtUsb a = at;
        if (a == null) return;
        String cnum = a.send("AT+CNUM", 1200);
        String cpms = a.send("AT+CPMS?", 1200);
        a.send("AT+CMGF=1", 800);
        String resp = a.send("AT+CMGL=\"ALL\"", 10000);
        a.send("AT+CMGF=0", 800);
        java.util.List<SmsMsg> list = SmsUtil.parseCmgl(resp);
        String own = SmsUtil.parseCnum(cnum);
        String cp = SmsUtil.parseCpms(cpms);
        int unread = 0;
        for (int i = 0; i < list.size(); i++) {
            if (list.get(i).unread()) unread++;
        }
        StringBuilder sb = new StringBuilder();
        for (int i = list.size() - 1; i >= 0; i--) {
            SmsMsg m = list.get(i);
            sb.append("#").append(m.index).append(" [").append(m.statusLabel()).append("] ")
                    .append(m.sender).append("  ").append(m.date).append("\n")
                    .append(m.body).append("\n\n");
        }
        setText(smsInfoView, "本机号码: " + (own.length() > 0 ? own : "—") + "   存储: " + (cp.length() > 0 ? cp : "—")
                + "   共 " + list.size() + " 条，未读 " + unread);
        setText(smsListView, sb.length() == 0 ? "（没有短信）" : sb.toString().trim());
        AppLog.d("短信已刷新: " + list.size() + " 条（未读 " + unread + "）");
    }

    private void sendSms() {
        if (!checkAt()) return;
        final String to = smsToEdit.getText().toString().trim();
        final String body = smsBodyEdit.getText().toString();
        if (to.length() == 0) {
            AppLog.d("短信: 请输入号码");
            return;
        }
        if (body.trim().length() == 0) {
            AppLog.d("短信: 内容为空");
            return;
        }
        runBg(new Runnable() {
            public void run() {
                AtUsb a = at;
                if (a == null) return;
                String pdu;
                try {
                    pdu = SmsUtil.buildPdu(to, body);
                } catch (Exception e) {
                    AppLog.d("短信: " + e.getMessage());
                    return;
                }
                a.send("AT+CMGF=0", 800);
                String resp = a.sendPrompt("AT+CMGS=" + SmsUtil.pduLength(pdu), pdu, 12000);
                boolean ok = resp.contains("+CMGS") && resp.contains("OK");
                if (ok) {
                    AppLog.d("短信发送成功 -> " + to);
                    runOnUiThread(new Runnable() {
                        public void run() {
                            smsBodyEdit.setText("");
                        }
                    });
                    readSmsBlocking();
                } else {
                    AppLog.d("短信发送失败: " + firstLine(resp));
                }
            }
        });
    }

    private void deleteSms() {
        if (!checkAt()) return;
        final String idx = smsIndexEdit.getText().toString().trim();
        if (idx.length() == 0) {
            AppLog.d("短信: 请输入要删除的序号");
            return;
        }
        runBg(new Runnable() {
            public void run() {
                AtUsb a = at;
                if (a == null) return;
                String r = a.send("AT+CMGD=" + idx, 2000);
                AppLog.d("删除短信 #" + idx + " -> " + firstLine(r));
                readSmsBlocking();
            }
        });
    }

    // ------------------------------------------------------------ hotspot
    private void refreshHotspot() {
        String txt;
        if (Build.VERSION.SDK_INT >= 21) {
            txt = "热点状态: 请在系统“热点设置”查看（Android 5.0+ 限制）";
        } else {
            Boolean s = HotspotHelper.isEnabled(this);
            txt = (s == null) ? "热点状态: 未知"
                    : ("热点状态: " + (s.booleanValue() ? "已开启" : "已关闭"));
        }
        setText(hotspotInfoView, txt);
    }

    private void hotspotClick(boolean enable) {
        boolean ok = HotspotHelper.toggle(this, enable);
        if (ok) {
            setText(hotspotInfoView, "热点状态: 已" + (enable ? "开启" : "关闭") + "（反射方式）");
        } else {
            refreshHotspot();
        }
        if (!ok) {
            new AlertDialog.Builder(this)
                    .setTitle("无法直接开关热点")
                    .setMessage("当前系统不允许第三方 App 直接开关热点（Android 5.0+ 常见；部分厂商 ROM 在 4.x 也会限制）。\n\n"
                            + "请点“打开热点设置”手动" + (enable ? "开启" : "关闭") + "。\n\n"
                            + "提示：Android 12+ 可在系统“热点设置”中打开“允许客户端使用 VPN”，让热点客户端使用本 App 的 ECM/VPN 连接；"
                            + "更早的系统热点客户端默认走手机自身网络，通常不会走 VPN。")
                    .setPositiveButton("打开热点设置", new DialogInterface.OnClickListener() {
                        public void onClick(DialogInterface d, int w) {
                            HotspotHelper.openSettings(MainActivity.this);
                        }
                    })
                    .setNegativeButton("取消", null)
                    .show();
        }
    }

    // ------------------------------------------------------------ parsers
    private static String rx(String resp, String pattern) {
        if (resp == null) return "";
        Matcher m = Pattern.compile(pattern).matcher(resp);
        return m.find() ? m.group(1).trim() : "";
    }

    private static String firstLine(String s) {
        if (s == null) return "";
        String t = s.replace('\r', ' ').replace('\n', ' ').trim();
        while (t.contains("  ")) t = t.replace("  ", " ");
        if (t.length() > 160) t = t.substring(0, 160) + "…";
        return t;
    }

    private static long hexv(String s) {
        try {
            return Long.parseLong(s.trim(), 16);
        } catch (Throwable t) {
            return -1;
        }
    }

    private static int decv(String s) {
        try {
            return Integer.parseInt(s.trim());
        } catch (Throwable t) {
            return -1;
        }
    }

    private static void appendHex(StringBuilder sb, String name, String v) {
        String s = v == null ? "" : v.trim();
        if (s.length() == 0) {
            sb.append(" ").append(name).append("=?");
            return;
        }
        long val = hexv(s);
        sb.append(" ").append(name).append("=").append(s);
        if (val >= 0) {
            sb.append("(0x").append(Long.toHexString(val)).append("=").append(val).append(")");
        }
    }

    private static String parseGtccinfo(String raw) {
        if (raw == null || raw.trim().length() == 0) return "（无返回）";
        StringBuilder out = new StringBuilder();
        String[] lines = raw.split("\\r?\\n");
        int mode = 0;
        int neighbors = 0;
        for (int i = 0; i < lines.length; i++) {
            String line = lines[i].trim();
            if (line.length() == 0) continue;
            String low = line.toLowerCase(Locale.US);
            if (low.contains("service cell")) {
                mode = 1;
                continue;
            }
            if (low.contains("neighbor cell")) {
                mode = 2;
                continue;
            }
            if (low.startsWith("+gtccinfo") || low.equals("ok") || low.startsWith("at+")) continue;
            if (mode == 0 || line.indexOf(',') < 0) continue;
            String[] f = line.split(",", -1);
            if (mode == 1) {
                if (f.length < 14) continue;
                int rat = decv(f[1]);
                int band = decv(f[8]);
                int bw = decv(f[9]);
                int snr = decv(f[10]);
                int rxlev = decv(f[11]);
                int rsrp = decv(f[12]);
                int rsrq = decv(f[13]);
                out.append("服务小区(RAT ").append(rat).append("): ");
                out.append("MCC/MNC ").append(f[2]).append("/").append(f[3]);
                appendHex(out, "TAC", f[4]);
                appendHex(out, "CellID", f[5]);
                appendHex(out, "EARFCN", f[6]);
                appendHex(out, "PCI", f[7]);
                if (band >= 0) {
                    out.append(" Band=").append(band >= 100 ? ("B" + (band - 100)) : ("B" + band));
                }
                if (bw >= 0) out.append(" 带宽=").append(bw * 100).append("kHz");
                if (snr >= 0) out.append(" RSSNR=").append(snr / 2.0).append("dB");
                if (rxlev >= 0) out.append(" RXLEV=").append(rxlev);
                if (rsrp >= 0) out.append(" RSRP=").append(rsrp == 0 ? "<-140" : (rsrp - 140)).append("dBm");
                if (rsrq >= 0) out.append(" RSRQ=").append(-19.5 + rsrq * 0.5).append("dB");
                out.append("\n");
            } else {
                if (neighbors >= 4 || f.length < 12) continue;
                int bw = decv(f[8]);
                int rsrp = decv(f[10]);
                int rsrq = decv(f[11]);
                out.append("邻区: ");
                appendHex(out, "EARFCN", f[6]);
                appendHex(out, "PCI", f[7]);
                if (bw >= 0) out.append(" 带宽=").append(bw * 100).append("kHz");
                if (rsrp >= 0) out.append(" RSRP=").append(rsrp == 0 ? "<-140" : (rsrp - 140)).append("dBm");
                if (rsrq >= 0) out.append(" RSRQ=").append(-19.5 + rsrq * 0.5).append("dB");
                out.append("\n");
                neighbors++;
            }
        }
        if (out.length() == 0) return "未能解析，原始返回:\n" + raw.trim();
        return out.toString().trim();
    }
}
