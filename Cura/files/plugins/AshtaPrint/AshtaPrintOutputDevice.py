# Copyright (c) 2026 Manfred Mueller
# This Cura plugin is released under the terms of the LGPLv3 or higher.
"""Writes the G-code to a temporary folder and opens it with AshtaPrint (Windows). It does nothing else:
no network access, no settings, no changes to the G-code."""

import ctypes
import os
import re
import shutil
import subprocess
import sys
import tempfile
import time

from UM.Application import Application
from UM.FileHandler.WriteFileJob import WriteFileJob
from UM.Logger import Logger
from UM.Mesh.MeshWriter import MeshWriter
from UM.Message import Message
from UM.OutputDevice import OutputDeviceError
from UM.OutputDevice.OutputDevice import OutputDevice
from UM.OutputDevice.OutputDevicePlugin import OutputDevicePlugin

GCODE = "text/x-gcode"
KEEP_SECONDS = 2 * 24 * 3600

_TEXTS = {
    "de": {
        "button": "Mit AshtaPrint prüfen",
        "tooltip": "Übergibt die Druckdatei an AshtaPrint und prüft sie dort",
        "writing": "Übergebe die Druckdatei an AshtaPrint …",
        "failed": "Die Übergabe an AshtaPrint hat nicht geklappt: {0}",
        "missing": "AshtaPrint wurde auf diesem PC nicht gefunden. Installiere es bitte und versuche es noch einmal.",
        "no_gcode": "Für diesen Drucker schreibt Cura keinen G-Code.",
    },
    "en": {
        "button": "Check with AshtaPrint",
        "tooltip": "Hands the print file to AshtaPrint and checks it there",
        "writing": "Handing the print file to AshtaPrint …",
        "failed": "Handing the file to AshtaPrint failed: {0}",
        "missing": "AshtaPrint was not found on this PC. Please install it and try again.",
        "no_gcode": "Cura does not write G-code for this printer.",
    },
}


def text(key):
    language = str(Application.getInstance().getPreferences().getValue("general/language") or "")
    return _TEXTS["de" if language.lower().startswith("de") else "en"][key]


def find_program():
    """Path of AshtaPrint.exe: the entry written by its installer first, then the default folder."""
    candidates = []
    try:
        import winreg
        path = r"Software\Microsoft\Windows\CurrentVersion\App Paths\AshtaPrint.exe"
        with winreg.OpenKey(winreg.HKEY_LOCAL_MACHINE, path, 0, winreg.KEY_READ | winreg.KEY_WOW64_64KEY) as key:
            candidates.append(winreg.QueryValueEx(key, "")[0])
    except (ImportError, OSError):
        pass
    for variable in ("ProgramW6432", "ProgramFiles"):
        if os.environ.get(variable):
            candidates.append(os.path.join(os.environ[variable], "AshtaPrint", "AshtaPrint.exe"))
    return next((c for c in candidates if os.path.isfile(c)), None)


def safe_name(name):
    """A file name that Windows accepts."""
    name = re.sub(r'[<>:"/\\|?*\x00-\x1f]', "_", name or "").strip(" .")[:120]
    if not name or re.fullmatch(r"(?i)(con|prn|aux|nul|com\d|lpt\d)(\..*)?", name):
        name = "Print_" + name
    return name


def new_folder():
    """One folder per hand-over, so that a file still in use never blocks the next one. Removes folders older than two days."""
    base = os.path.join(tempfile.gettempdir(), "AshtaPrint-Cura")
    os.makedirs(base, exist_ok = True)
    for entry in os.scandir(base):
        try:
            if entry.is_dir(follow_symlinks = False) and time.time() - entry.stat().st_mtime > KEEP_SECONDS:
                shutil.rmtree(entry.path, ignore_errors = True)
        except OSError:
            pass
    return tempfile.mkdtemp(prefix = time.strftime("%Y%m%d-%H%M%S-"), dir = base)


def start(program, file_name):
    # Cura is packaged with PyInstaller. The started program would otherwise inherit its DLL search path.
    bundle = getattr(sys, "_MEIPASS", None)
    windll = getattr(ctypes, "windll", None)
    if bundle and windll:
        windll.kernel32.SetDllDirectoryW(None)
    try:
        subprocess.Popen([program, file_name], cwd = os.path.dirname(program), close_fds = True)
    finally:
        if bundle and windll:
            windll.kernel32.SetDllDirectoryW(bundle)


class AshtaPrintOutputDevice(OutputDevice):
    def __init__(self):
        super().__init__("ashtaprint")
        self.setName("AshtaPrint")
        self.setShortDescription(text("button"))
        self.setDescription(text("tooltip"))
        self.setIconName("save")
        # Ahead of "Save to Disk", but behind a connected printer such as OctoPrint.
        self.setPriority(1)
        self._writing = False

    def requestWrite(self, nodes, file_name = None, limit_mimetypes = False, file_handler = None, filter_by_machine = False, **kwargs):
        if self._writing:
            raise OutputDeviceError.DeviceBusyError()
        if find_program() is None:
            raise OutputDeviceError.WriteRequestFailedError(text("missing"))
        writer = Application.getInstance().getMeshFileHandler().getWriterByMimeType(GCODE)
        if writer is None:
            raise OutputDeviceError.WriteRequestFailedError(text("no_gcode"))

        try:
            path = os.path.join(new_folder(), safe_name(file_name) + ".gcode")
            stream = open(path, "wt", encoding = "utf-8", newline = "\n")
        except OSError as e:
            raise OutputDeviceError.WriteRequestFailedError(text("failed").format(e)) from e

        # Cura applies the post-processing scripts on this signal, so it has to come before writing.
        self.writeStarted.emit(self)
        job = WriteFileJob(writer, stream, nodes, MeshWriter.OutputMode.TextMode, {"mime_type": GCODE})
        job.setFileName(path)
        message = Message(text("writing"), 0, False, -1, "AshtaPrint")
        message.show()
        job.setMessage(message)
        job.progress.connect(self._on_progress)
        job.finished.connect(self._on_finished)
        self._writing = True
        job.start()

    def _on_progress(self, job, progress):
        self.writeProgress.emit(self, progress)

    def _on_finished(self, job):
        self._writing = False
        error = job.getError()
        try:
            job.getStream().close()
            if error is None:
                program = find_program()
                if program is None:
                    error = text("missing")
                else:
                    start(program, job.getFileName())
        except OSError as e:
            error = error or e

        self.writeFinished.emit(self)
        if error is None:
            self.writeSuccess.emit(self)
            return
        Logger.log("e", "AshtaPrint: %s", error)
        Message(text("failed").format(error), title = "AshtaPrint", message_type = Message.MessageType.ERROR).show()
        self.writeError.emit(self)


class AshtaPrintOutputDevicePlugin(OutputDevicePlugin):
    def start(self):
        self.getOutputDeviceManager().addOutputDevice(AshtaPrintOutputDevice())

    def stop(self):
        self.getOutputDeviceManager().removeOutputDevice("ashtaprint")
