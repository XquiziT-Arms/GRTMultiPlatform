"""Drives the Chrono Importer's real grt_ipc.py (vendored from GRT-Chrono-Importer 2df2c17)
against GRTMultiPlatform's PluginHost, for CompatTests.ChronoImporterClient_AttachesAndLoads.

Launched by the host as a plugin: python -I harness.py --ipcport <port> <load.grtload> <out.json>
Writes {"attached", "load", "ontop", "tab", "error"} to out.json and exits.
"""
import json
import os
import queue
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import grt_ipc  # noqa: E402


def main():
    port = grt_ipc.parse_args_for_port(sys.argv)
    load, out = sys.argv[-2], sys.argv[-1]
    events = queue.Queue()
    client = grt_ipc.GRTClient(port, on_event=lambda name, payload: events.put((name, payload)))
    result = {"attached": None, "load": None, "ontop": None, "tab": None, "error": None}

    def event(name):
        while True:
            n, p = events.get(timeout=10)
            if n == name:
                return p

    def reply(command):
        while True:
            n, p = events.get(timeout=10)
            if n == "Result" and p.get("command") == command:
                return p

    try:
        client.connect()
        result["attached"] = event("Event_Attached")
        client.load_file(load)
        result["load"] = reply("Load_File")
        client.get_tab_on_top()
        result["ontop"] = reply("Get_TabOnTop")
        client.get_tab(result["ontop"]["values"]["tabhandle"])
        result["tab"] = reply("Get_Tab")
    except Exception as e:  # report every failure through out.json; never hang the test
        result["error"] = repr(e)
    with open(out, "w", encoding="utf-8") as f:
        json.dump(result, f)
    client.close()


if __name__ == "__main__":
    main()
