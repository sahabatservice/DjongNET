# DjongNET zero-dependency multi-stage production container
# Zero external NuGet packages are restored or referenced.

FROM mcr.microsoft.com/dotnet/sdk:9.0 AS build

WORKDIR /src

# Copy framework library and example project sources
COPY src/DjongNET ./src/DjongNET
COPY examples/hello-rpc ./examples/hello-rpc

# Publish Release build using only the .NET 9 BCL (zero external NuGet packages)
RUN dotnet publish examples/hello-rpc/HelloRpc.csproj \
    -c Release \
    -o /app/publish \
    /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/runtime:9.0 AS runtime

ENV DJONG_ENV=production \
    DOTNET_ENVIRONMENT=Production \
    PORT=5000

WORKDIR /app

COPY --from=build /app/publish ./

# Use the built-in non-root app user provided by .NET 9 runtime images
USER $APP_UID

EXPOSE 5000

HEALTHCHECK --interval=30s --timeout=5s --start-period=10s --retries=3 \
  CMD bash -c 'exec 3<>/dev/tcp/127.0.0.1/5000 && printf "GET /__djong/health HTTP/1.1\r\nHost: localhost\r\nConnection: close\r\n\r\n" >&3 && grep -q "200" <&3'

ENTRYPOINT ["dotnet", "HelloRpc.dll"]
