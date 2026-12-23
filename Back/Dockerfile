# syntax=docker/dockerfile:1
FROM mcr.microsoft.com/dotnet/sdk:10.0.404 AS build
WORKDIR /src
COPY global.json Directory.Build.props Directory.Packages.props ./
COPY Back/ Back/
RUN dotnet publish Back/src/Nexo.Api/Nexo.Api.csproj -c Release -o /app --nologo

FROM mcr.microsoft.com/dotnet/aspnet:10.0.16 AS runtime
# libgssapi-krb5-2: Npgsql la busca al conectar. /keys guarda las claves de DataProtection (volumen persistente).
RUN apt-get update \
 && apt-get install -y --no-install-recommends libgssapi-krb5-2 \
 && rm -rf /var/lib/apt/lists/* \
 && mkdir /keys && chown "$APP_UID" /keys
WORKDIR /app
COPY --from=build /app .
ARG NEXO_COMMIT
ENV NEXO_COMMIT=$NEXO_COMMIT
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "Nexo.Api.dll"]
