.PHONY: all unpack smapi mods bundle apk apk-x64 dev-apk dev-apk-x64 native-x64 push-smapi push-mods emu clean

ADB ?= $(HOME)/Android/Sdk/platform-tools/adb
ADB_SERIAL ?= emulator-5554
MODS_REMOTE := /storage/emulated/0/Android/data/abc.smapi.gameloader/files/Mods
SMAPI_REMOTE := /storage/emulated/0/Android/data/abc.smapi.gameloader/files/Stardew Assemblies

all: apk

unpack:
	python3 tools/unpack-modpack.py

smapi:
	./tools/build-smapi.sh

mods:
	./tools/build-mods.sh

bundle: smapi mods
	python3 tools/pack-bundle.py

native-x64:
	./tools/native-x64/build-native-x64.sh
	python3 tools/native-x64/patch-monosgen-x64.py

apk: bundle
	./tools/build-apk.sh Release arm64

apk-x64: bundle
	./tools/build-apk.sh Release x64

dev-apk: bundle
	./tools/build-apk.sh Dev arm64

dev-apk-x64: bundle
	./tools/build-apk.sh Dev x64

# Fast inner-dev loop (~3-5s) without rebuilding 457 MB APK:
push-smapi: smapi
	$(ADB) -s $(ADB_SERIAL) push "smapi/src/SMAPI/bin/ARM64/Android Release/StardewModdingAPI.dll" "$(SMAPI_REMOTE)/StardewModdingAPI.dll"

push-mods: mods
	$(ADB) -s $(ADB_SERIAL) push build/mods-built/. "$(MODS_REMOTE)/"

emu:
	./tools/emulator/run-emulator.sh RedmiNote13ProPlus_API35_x86_64 -no-boot-anim

clean:
	rm -rf build/ dist/ launcher/Launcher/Assets/bundle/
