FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build

WORKDIR /src

COPY backend/SimonAguas.API/SimonAguas.API.csproj backend/SimonAguas.API/

RUN dotnet restore backend/SimonAguas.API/SimonAguas.API.csproj

COPY backend/SimonAguas.API/ backend/SimonAguas.API/

RUN dotnet publish backend/SimonAguas.API/SimonAguas.API.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime

WORKDIR /app

# OCR no próprio servidor, sem enviar a imagem ao provedor de IA.
RUN apt-get update \
    && apt-get install -y --no-install-recommends tesseract-ocr tesseract-ocr-por gosu \
    && tesseract --list-langs | grep -x por \
    && rm -rf /var/lib/apt/lists/*

COPY --from=build /app/publish .
COPY frontend/public/ ./wwwroot/

ENV ASPNETCORE_ENVIRONMENT=Production

# O volume Railway é montado após o build e pode pertencer a root.
# Ajusta somente o caminho fixo das chaves e abandona os privilégios.
USER root

ENTRYPOINT ["/bin/sh", "-ec", "if [ -n \"${Seguranca__DiretorioChaves:-}\" ]; then [ \"$Seguranca__DiretorioChaves\" = /app/keys ] || { echo 'Diretorio de chaves incompatível com o container' >&2; exit 1; }; [ -d /app/keys ] && [ ! -L /app/keys ] || { echo 'Volume de chaves indisponível' >&2; exit 1; }; chown app:app /app/keys; chmod 700 /app/keys; fi; umask 077; exec gosu app dotnet SimonAguas.API.dll", "--"]
