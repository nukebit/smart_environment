# ---------- 1. Frontend bouwen (React) ----------
FROM node:22-alpine AS frontend
WORKDIR /src/frontend
COPY frontend/package.json frontend/package-lock.json ./
RUN npm ci
COPY frontend/ ./
# vite zet de build in ../backend/wwwroot (zie vite.config.ts)
RUN npm run build

# ---------- 2. Backend bouwen (.NET 10) ----------
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS backend
WORKDIR /src
COPY backend/SmartEnvironment.Api.csproj backend/
RUN dotnet restore backend/SmartEnvironment.Api.csproj
COPY backend/ backend/
COPY --from=frontend /src/backend/wwwroot backend/wwwroot
RUN dotnet publish backend/SmartEnvironment.Api.csproj -c Release -o /app/publish --no-restore

# ---------- 3. De app draaien ----------
FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=backend /app/publish .
# Map voor de SQLite-database, waar de app mag schrijven
RUN mkdir -p /app/data && chown -R $APP_UID /app/data
ENV ConnectionStrings__Auth="Data Source=/app/data/auth.db"
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["dotnet", "SmartEnvironment.Api.dll"]