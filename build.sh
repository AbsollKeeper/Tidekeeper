#!/bin/sh
# Compiles Tidekeeper and installs it into the BepInEx plugins folder.
# Usage: sh build.sh   (or: sh build.sh nocopy  to only compile)
set -e
cd "$(dirname "$0")"

GAME="D:/SteamLibrary/steamapps/common/Valheim"
MW="$GAME/valheim_Data/Managed"
CSC="/c/Windows/Microsoft.NET/Framework64/v4.0.30319/csc.exe"

mkdir -p bin
# the rod mask painted by the user (editor/rod_painter.html), once it exists
RES=""
for f in rod_parts.txt rod_handle.txt rod_worn.png; do [ -f res/$f ] && RES="$RES -resource:res/$f,Tidekeeper.$f"; done
"$CSC" -noconfig -nologo -nostdlib -optimize+ -codepage:65001 \
  -target:library -out:bin/Tidekeeper.dll \
  -r:"$MW/mscorlib.dll" -r:"$MW/netstandard.dll" -r:"$MW/System.dll" -r:"$MW/System.Core.dll" \
  -r:"$MW/UnityEngine.dll" -r:"$MW/UnityEngine.CoreModule.dll" -r:"$MW/UnityEngine.PhysicsModule.dll" -r:"$MW/UnityEngine.InputLegacyModule.dll" \
  -r:"$MW/UnityEngine.AudioModule.dll" -r:"$MW/UnityEngine.AnimationModule.dll" -r:"$MW/UnityEngine.UnityWebRequestModule.dll" \
  -r:"$MW/UnityEngine.UnityWebRequestAudioModule.dll" -r:"$MW/UnityEngine.ImageConversionModule.dll" -r:"$MW/UnityEngine.ParticleSystemModule.dll" \
  -r:"$MW/UnityEngine.UI.dll" -r:"$MW/UnityEngine.UIModule.dll" -r:"$MW/UnityEngine.IMGUIModule.dll" -r:"$MW/UnityEngine.TextRenderingModule.dll" -r:"$MW/Unity.TextMeshPro.dll" -r:"$MW/assembly_guiutils.dll" \
  -r:"$MW/assembly_valheim.dll" -r:"$MW/Splatform.dll" -r:"$MW/assembly_utils.dll" -r:"$MW/SoftReferenceableAssets.dll" \
  -r:"$GAME/BepInEx/core/BepInEx.dll" -r:"$GAME/BepInEx/core/0Harmony.dll" \
  $RES -recurse:'src\*.cs'

if [ "$1" != "nocopy" ]; then
  mkdir -p "$GAME/BepInEx/plugins/Tidekeeper"
  cp bin/Tidekeeper.dll "$GAME/BepInEx/plugins/Tidekeeper/"
  echo "Instalado em $GAME/BepInEx/plugins/Tidekeeper/"
fi
