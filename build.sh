#!/bin/sh
# Cloudflare Pages build script for WebMan Plaza (see
# https://developers.cloudflare.com/pages/framework-guides/deploy-a-blazor-site/)
curl -sSL https://dot.net/v1/dotnet-install.sh > dotnet-install.sh
chmod +x dotnet-install.sh
./dotnet-install.sh -c 11.0 -InstallDir ./dotnet
./dotnet/dotnet publish web/WebMan.Web.csproj -c Release -o output
