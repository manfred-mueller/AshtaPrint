# Copyright (c) 2026 Manfred Mueller
# This Cura plugin is released under the terms of the LGPLv3 or higher.

from . import AshtaPrintOutputDevice


def getMetaData():
    return {}


def register(app):
    return {"output_device": AshtaPrintOutputDevice.AshtaPrintOutputDevicePlugin()}
