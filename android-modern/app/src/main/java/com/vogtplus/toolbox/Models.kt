package com.vogtplus.toolbox

import java.util.Locale

data class DeviceInfo(
    val model: String = "",
    val revision: String = "",
    val imei: String = "",
    val iccid: String = "",
    val sim: String = "",
    val slot: String = "",
    val signal: String = "",
    val operator: String = "",
    val reg: String = "",
    val usbMode: String = "",
    val adb: String = "",
    val gtrndis: String = "",
    val cgpaddr: String = ""
)

data class CellInfo(
    val serving: Boolean,
    val rat: String = "",
    val mcc: String = "",
    val mnc: String = "",
    val tac: String = "",
    val cellId: String = "",
    val earfcn: String = "",
    val pci: String = "",
    val band: String = "",
    val bandwidth: String = "",
    val rssnr: String = "",
    val rxlev: String = "",
    val rsrp: String = "",
    val rsrq: String = ""
)

data class DiagUi(
    val serving: CellInfo?,
    val neighbors: List<CellInfo>,
    val csq: String,
    val cops: String,
    val cereg: String,
    val creg: String,
    val gtrat: String,
    val raw: String
)

object AtParse {
    fun rx(resp: String?, pattern: String): String {
        if (resp == null) return ""
        return try {
            Regex(pattern).find(resp)?.groupValues?.getOrNull(1)?.trim() ?: ""
        } catch (t: Throwable) {
            ""
        }
    }

    fun firstLine(s: String?): String {
        if (s == null) return ""
        val t = s.replace('\r', ' ').replace('\n', ' ').replace(Regex("\\s+"), " ").trim()
        return if (t.length > 160) t.take(160) + "…" else t
    }

    fun slotText(slot: String): String = when (slot) {
        "0" -> "物理 SIM"
        "1" -> "内置 SIM"
        else -> "—"
    }

    private fun hexValue(s: String): Long? = s.trim().toLongOrNull(16)

    private fun dec(s: String): Int? = s.trim().toIntOrNull()

    private fun hexDisplay(s: String): String {
        val t = s.trim()
        if (t.isEmpty()) return "—"
        val v = hexValue(t) ?: return t
        return "0x${t.uppercase(Locale.US)} ($v)"
    }

    private fun bandText(band: Int?): String = when {
        band == null -> "—"
        band >= 100 -> "B${band - 100}"
        else -> "B$band"
    }

    private fun bwText(bw: Int?): String {
        if (bw == null) return "—"
        val khz = bw * 100
        return if (khz >= 1000 && khz % 1000 == 0) "${khz / 1000} MHz" else "$khz kHz"
    }

    private fun snrText(n: Int?): String = if (n == null) "—" else String.format(Locale.US, "%.1f dB", n / 2.0)

    private fun rsrpText(idx: Int?): String {
        if (idx == null) return "—"
        return if (idx == 0) "< -140 dBm" else "${idx - 140} dBm"
    }

    private fun rsrqText(idx: Int?): String =
        if (idx == null) "—" else String.format(Locale.US, "%.1f dB", -19.5 + idx * 0.5)

    fun parseDiag(raw: String, csq: String, cops: String, cereg: String, creg: String, gtrat: String): DiagUi {
        var serving: CellInfo? = null
        val neighbors = ArrayList<CellInfo>()
        var mode = 0
        for (rawLine in raw.split(Regex("\\r?\\n"))) {
            val line = rawLine.trim()
            if (line.isEmpty()) continue
            val low = line.lowercase(Locale.US)
            if (low.contains("service cell")) {
                mode = 1
                continue
            }
            if (low.contains("neighbor cell")) {
                mode = 2
                continue
            }
            if (low.startsWith("+gtccinfo") || low == "ok" || low.startsWith("at+")) continue
            if (mode == 0 || !line.contains(',')) continue
            val f = line.split(",")
            if (mode == 1) {
                if (f.size < 14) continue
                val rat = dec(f[1])
                val band = dec(f[8])
                val bw = dec(f[9])
                val snr = dec(f[10])
                val rsrp = dec(f[12])
                val rsrq = dec(f[13])
                serving = CellInfo(
                    serving = true,
                    rat = rat?.toString() ?: f[1],
                    mcc = f[2],
                    mnc = f[3],
                    tac = hexDisplay(f[4]),
                    cellId = hexDisplay(f[5]),
                    earfcn = hexDisplay(f[6]),
                    pci = hexDisplay(f[7]),
                    band = bandText(band),
                    bandwidth = bwText(bw),
                    rssnr = snrText(snr),
                    rxlev = f[11].trim().ifEmpty { "—" },
                    rsrp = rsrpText(rsrp),
                    rsrq = rsrqText(rsrq)
                )
            } else {
                if (neighbors.size >= 4 || f.size < 12) continue
                val bw = dec(f[8])
                val rsrp = dec(f[10])
                val rsrq = dec(f[11])
                neighbors.add(
                    CellInfo(
                        serving = false,
                        rat = dec(f[1])?.toString() ?: f[1],
                        mcc = f[2],
                        mnc = f[3],
                        tac = hexDisplay(f[4]),
                        cellId = hexDisplay(f[5]),
                        earfcn = hexDisplay(f[6]),
                        pci = hexDisplay(f[7]),
                        bandwidth = bwText(bw),
                        rsrp = rsrpText(rsrp),
                        rsrq = rsrqText(rsrq)
                    )
                )
            }
        }
        return DiagUi(serving, neighbors, csq, cops, cereg, creg, gtrat, raw)
    }
}
