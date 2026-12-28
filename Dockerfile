FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY global.json Directory.Build.props LICENSE NOTICE THIRD-PARTY-NOTICES.txt ./
COPY WitseeApi/WitseeApi.csproj WitseeApi/
COPY WitseeCompanion.Api/WitseeCompanion.Api.csproj WitseeCompanion.Api/
COPY WitseeCompanion.Web/WitseeCompanion.Web.csproj WitseeCompanion.Web/
RUN dotnet restore WitseeCompanion.Web/WitseeCompanion.Web.csproj

COPY WitseeApi/ WitseeApi/
COPY WitseeCompanion.Api/ WitseeCompanion.Api/
COPY WitseeCompanion.Web/ WitseeCompanion.Web/
RUN dotnet publish WitseeCompanion.Web/WitseeCompanion.Web.csproj \
    --configuration Release --no-restore -p:UseAppHost=false --output /publish

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app

RUN apt-get update \
    && apt-get install -y --no-install-recommends openssl \
    && rm -rf /var/lib/apt/lists/* \
    && install -d -m 0700 -o app -g app /var/lib/witsee-companion /var/lib/witsee-companion-protection

COPY --from=build /publish/ ./
COPY --chmod=0755 deploy/docker/entrypoint.sh /usr/local/bin/witsee-companion-entrypoint

ENV ASPNETCORE_HTTP_PORTS=5080 \
    Storage__DataDirectory=/var/lib/witsee-companion \
    Storage__KeyProtectionCertificatePath=/var/lib/witsee-companion-protection/certificate/key-protection.pfx \
    Storage__KeyProtectionCertificatePasswordFile=/var/lib/witsee-companion-protection/certificate/key-protection.password
EXPOSE 5080

USER app
ENTRYPOINT ["/usr/local/bin/witsee-companion-entrypoint"]
CMD ["dotnet", "WitseeCompanion.Web.dll"]
