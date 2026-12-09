#!/usr/bin/env bash
# 构建 Windows x64 自包含便携发布包，并生成 SHA-256 校验和。
# 用法：VERSION=1.0.0-beta.1 ./scripts/pack-windows.sh
# 产物：artifacts/release/BAWindowsTools-win-x64.zip、artifacts/release/SHA256SUMS

set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
ROOT="$(cd "${SCRIPT_DIR}/.." && pwd)"

# 复用开发环境配置（Homebrew dotnet@10、NuGet 缓存路径等）。
if [ -f "${ROOT}/scripts/env.sh" ]; then
    # shellcheck disable=SC1091
    source "${ROOT}/scripts/env.sh"
fi

VERSION="${VERSION:-1.0.0-beta.1}"
OUT_DIR="${ROOT}/artifacts/release"
PUBLISH_DIR="${OUT_DIR}/publish"
ZIP_NAME="BAWindowsTools-win-x64.zip"
ZIP_PATH="${OUT_DIR}/${ZIP_NAME}"

echo "==> 清理输出目录：${OUT_DIR}"
rm -rf "${OUT_DIR}"
mkdir -p "${OUT_DIR}"

echo "==> 发布 BAWindowsTools ${VERSION}（win-x64，自包含）"
dotnet publish "${ROOT}/src/BAWindowsTools.App/BAWindowsTools.App.csproj" \
    --configuration Release \
    -r win-x64 \
    --self-contained true \
    -p:Version="${VERSION}" \
    -p:DebugType=None \
    -p:DebugSymbols=false \
    -o "${PUBLISH_DIR}"

echo "==> 发布 Helper（win-x64，自包含）"
dotnet publish "${ROOT}/src/BAWindowsTools.Helper/BAWindowsTools.Helper.csproj" \
    --configuration Release \
    -r win-x64 \
    --self-contained true \
    -p:Version="${VERSION}" \
    -p:DebugType=None \
    -p:DebugSymbols=false \
    -o "${PUBLISH_DIR}"

echo "==> 清理调试符号并补充说明文件"
find "${PUBLISH_DIR}" -type f -name '*.pdb' -delete
cp "${ROOT}/LICENSE" "${PUBLISH_DIR}/LICENSE"
if [ -f "${ROOT}/docs/install.md" ]; then
    cp "${ROOT}/docs/install.md" "${PUBLISH_DIR}/INSTALL.md"
fi

for required in \
    BAWindowsTools.App.exe \
    BAWindowsTools.Helper.exe \
    LICENSE \
    INSTALL.md \
    rules/core/cleaner.rules.json \
    rules/core/debloat.items.json; do
    if [ ! -f "${PUBLISH_DIR}/${required}" ]; then
        echo "错误：发布目录缺少 ${required}" >&2
        exit 1
    fi
done

if find "${PUBLISH_DIR}" -type f -name '*.pdb' | grep -q .; then
    echo "错误：发布目录仍包含 .pdb 调试符号" >&2
    exit 1
fi

echo "==> 打包 ${ZIP_NAME}"
(
    cd "${PUBLISH_DIR}"
    zip -qr "../${ZIP_NAME}" .
)

if [ ! -f "${ZIP_PATH}" ]; then
    echo "错误：发布包未生成：${ZIP_PATH}" >&2
    exit 1
fi

if ! command -v unzip >/dev/null 2>&1; then
    echo "错误：未找到 unzip，无法校验发布包内容。" >&2
    exit 1
fi

ZIP_ENTRIES="$(unzip -Z1 "${ZIP_PATH}")"

for required in \
    BAWindowsTools.App.exe \
    BAWindowsTools.Helper.exe \
    LICENSE \
    INSTALL.md \
    rules/core/cleaner.rules.json \
    rules/core/debloat.items.json; do
    if ! grep -Fxq "${required}" <<< "${ZIP_ENTRIES}"; then
        echo "错误：发布 zip 缺少 ${required}" >&2
        exit 1
    fi
done

if grep -Eq '\.pdb$' <<< "${ZIP_ENTRIES}"; then
    echo "错误：发布 zip 仍包含 .pdb 调试符号" >&2
    exit 1
fi

echo "==> 生成 SHA-256 校验和"
if command -v shasum >/dev/null 2>&1; then
    HASH="$(shasum -a 256 "${ZIP_PATH}" | awk '{print $1}')"
elif command -v sha256sum >/dev/null 2>&1; then
    HASH="$(sha256sum "${ZIP_PATH}" | awk '{print $1}')"
else
    echo "错误：未找到 shasum 或 sha256sum，无法生成 SHA-256。" >&2
    exit 1
fi
HASH="$(printf '%s' "${HASH}" | tr '[:upper:]' '[:lower:]')"
printf '%s  %s\n' "${HASH}" "${ZIP_NAME}" > "${OUT_DIR}/SHA256SUMS"

SIZE_BYTES="$(wc -c < "${ZIP_PATH}" | tr -d ' ')"
SIZE_HUMAN="$(du -h "${ZIP_PATH}" | cut -f1)"

echo
echo "发布完成"
echo "  版本:     ${VERSION}"
echo "  发布包:   ${ZIP_PATH}"
echo "  大小:     ${SIZE_HUMAN}（${SIZE_BYTES} 字节）"
echo "  SHA-256:  ${HASH}"
echo "  校验和:   ${OUT_DIR}/SHA256SUMS"
