FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

COPY ["Data_Access_Layer/Data_Access_Layer.csproj", "Data_Access_Layer/"]
COPY ["BusinessLayer/Business_Layer.csproj", "BusinessLayer/"]
COPY ["QuranCenterManager_API/QuranCenterManager_API.csproj", "QuranCenterManager_API/"]

RUN dotnet restore "QuranCenterManager_API/QuranCenterManager_API.csproj"

COPY . .
WORKDIR /src/QuranCenterManager_API
RUN dotnet publish "QuranCenterManager_API.csproj" \
    --configuration Release \
    --output /app/publish \
    --no-restore \
    -p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS runtime
WORKDIR /app

# pg_dump 18 ليطابق خادم postgres:18 — عميل أقدم يرفض النسخ من خادم أحدث.
# مطلوب لزر «نسخة احتياطية» في صفحة الإعدادات.
RUN set -eux; \
    apt-get update; \
    apt-get install -y --no-install-recommends ca-certificates curl gnupg; \
    install -d /usr/share/postgresql-common/pgdg; \
    curl -fsSL https://www.postgresql.org/media/keys/ACCC4CF8.asc \
      -o /usr/share/postgresql-common/pgdg/apt.postgresql.org.asc; \
    echo "deb [signed-by=/usr/share/postgresql-common/pgdg/apt.postgresql.org.asc] https://apt.postgresql.org/pub/repos/apt bookworm-pgdg main" \
      > /etc/apt/sources.list.d/pgdg.list; \
    apt-get update; \
    apt-get install -y --no-install-recommends postgresql-client-18; \
    apt-get purge -y --auto-remove curl gnupg; \
    rm -rf /var/lib/apt/lists/*; \
    pg_dump --version

ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080

COPY --from=build /app/publish .
USER $APP_UID

ENTRYPOINT ["dotnet", "QuranCenterManager_API.dll"]
