#!/bin/sh
if pidof vogt_voice >/dev/null 2>&1; then exit 0; fi
/data/smd_pkt_tool patch 0xc26f0c00 28 apr_audio_svc
setsid /data/vogt_voice 0 32 > /data/vogt_voice.log 2>&1 < /dev/null &
