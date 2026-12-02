#!/bin/sh
set -eu

echo "Installing build tools and application dependencies..."
echo "---------------------------------------------------------------"
pacman -Sy --noconfirm \
    dotnet-sdk-10.0 \
    dotnet-host \
    dotnet-runtime-10.0 \
    vulkan-tools \
    clinfo \
    mesa \
    mesa-utils \
    libva-utils \
    patchelf \
    pciutils \
    desktop-file-utils \
    hicolor-icon-theme \
    clang \
    zlib \
    imagemagick

echo "Installing debloated packages (Mesa without LLVM)..."
echo "---------------------------------------------------------------"
get-debloated-pkgs --add-common --prefer-nano

# The 512x512 app icon is ~454 KB; the fixed 128 KiB SquashFS metadata sidecar
# needs a 256x256 copy so thumbnailers that only understand SquashFS can read it.
mkdir -p ./AppDir
magick ./Assets/app_icon.png -resize 256x256! -depth 8 -strip \
	-define png:compression-level=9 ./AppDir/.DirIcon
cp ./AppDir/.DirIcon ./AppDir/gpu_t.png
