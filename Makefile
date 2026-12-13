.PHONY: all unpack smapi mods bundle apk dev-apk push-smapi push-mods push-i18n clean

ADB ?= $(HOME)/Android/Sdk/platform-tools/adb
ADB_SERIAL ?= emulator-5554
APP_ID := com.qninhdt.svve
SMAPI_REMOTE := /storage/emulated/0/Android/data/$(APP_ID)/files/Stardew Assemblies

all: apk

unpack:
	python3 tools/unpack-modpack.py

smapi:
	./tools/build-smapi.sh

mods: smapi
	./tools/build-mods.sh

bundle: smapi mods
	DOTNET_ROLL_FORWARD=Major python3 tools/pack-bundle.py

apk: bundle
	./tools/build-apk.sh Release arm64

dev-apk: bundle
	./tools/build-apk.sh Dev arm64

# Fast inner-dev loop (~3-5s) without rebuilding 457 MB APK:
push-smapi: smapi
	$(ADB) -s $(ADB_SERIAL) push "smapi/src/SMAPI/bin/Android Release/StardewModdingAPI.dll" "$(SMAPI_REMOTE)/StardewModdingAPI.dll"

push-mods: mods
	$(ADB) -s $(ADB_SERIAL) shell run-as $(APP_ID) mkdir -p no_backup/Mods
	tar -C build/mods-built -cf - . | $(ADB) -s $(ADB_SERIAL) shell -T run-as $(APP_ID) tar -xf - -C no_backup/Mods

push-i18n:
	$(ADB) -s $(ADB_SERIAL) shell run-as $(APP_ID) mkdir -p no_backup/i18n
	tar -C i18n -cf - en vi | $(ADB) -s $(ADB_SERIAL) shell -T run-as $(APP_ID) tar -xf - -C no_backup/i18n

clean:
	rm -rf build/ dist/ launcher/Launcher/Assets/bundle/ launcher/Launcher/Assets/i18n/ launcher/Launcher/Assets/Content/

.PHONY: release
release: bundle
	python3 tools/release-svve.py "$(TAG)" --auto $(foreach dir,$(HISTORY),--history "$(dir)") $(RELEASE_ARGS)
