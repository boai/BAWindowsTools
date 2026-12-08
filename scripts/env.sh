#!/usr/bin/env bash
# macOS / Homebrew 开发环境。用法：source scripts/env.sh
# 如果 dotnet 已在 PATH 中，脚本不会覆盖现有配置。

if ! command -v dotnet >/dev/null 2>&1 && command -v brew >/dev/null 2>&1; then
    DOTNET_PREFIX="$(brew --prefix dotnet@10 2>/dev/null || true)"
    if [ -n "${DOTNET_PREFIX}" ]; then
        export DOTNET_ROOT="${DOTNET_PREFIX}/libexec"
        export PATH="${DOTNET_PREFIX}/bin:${PATH}"
    fi
fi

# 这台机器上 ~/.local/share/NuGet 属于 root，NuGet 默认 HTTP 缓存不可写。
export NUGET_HTTP_CACHE_PATH="${NUGET_HTTP_CACHE_PATH:-$HOME/.nuget/http-cache}"
mkdir -p "${NUGET_HTTP_CACHE_PATH}"
