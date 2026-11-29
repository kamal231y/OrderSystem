# Running OrderSystem on Docker

This guide explains how to containerize and run `OrderSystem.Api` using Docker and Docker Compose, including persistent SQLite storage and JWT configuration.

---

## 1. Prerequisites

- [Docker Desktop](https://www.docker.com/products/docker-desktop/) (or Docker Engine + Docker Compose)

---

## 2. Create `Dockerfile`

Create a file named `Dockerfile` in the solution root (`OrderSystem/`):

```dockerfile
# Stage 1: Build & Publish
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

COPY OrderSystem.sln ./
COPY src/OrderSystem.Api/OrderSystem.Api.csproj src/OrderSystem.Api/
COPY tests/OrderSystem.Tests/OrderSystem.Tests.csproj tests/OrderSystem.Tests/
RUN dotnet restore src/OrderSystem.Api/OrderSystem.Api.csproj

COPY . .
RUN dotnet publish src/OrderSystem.Api/OrderSystem.Api.csproj -c Release -o /app/publish --no-restore

# Stage 2: Runtime
FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS final
WORKDIR /app

# Directory for persistent SQLite database
RUN mkdir -p /app/data

ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080

COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "OrderSystem.Api.dll"]
```

### Recommended `.dockerignore`

Create `.dockerignore` in the solution root (`OrderSystem/`) to keep the build context small and avoid copying local build artifacts or database files:

```text
**/bin/
**/obj/
**/*.db
**/*.db-shm
**/*.db-wal
.vs/
.git/
```

---

## 3. Build & Run with Docker CLI

1. **Build the image** (from the solution root):
   ```bash
   docker build -t ordersystem-api:latest .
   ```

2. **Run the container**:
   - `Jwt__Key` **must** be provided via environment variable (especially in `Production`, where `appsettings.Development.json` is not loaded).
   - Mount a named volume to `/app/data` and set `ConnectionStrings__Default` so the SQLite database persists across container restarts.

   **PowerShell**:
   ```powershell
   docker run -d `
     --name ordersystem-api `
     -p 8080:8080 `
     -e ASPNETCORE_ENVIRONMENT=Development `
     -e Jwt__Key="replace-with-a-random-string-of-at-least-32-characters" `
     -e ConnectionStrings__Default="Data Source=/app/data/ordersystem.db" `
     -v ordersystem_data:/app/data `
     ordersystem-api:latest
   ```

   **Bash (Linux / macOS)**:
   ```bash
   docker run -d \
     --name ordersystem-api \
     -p 8080:8080 \
     -e ASPNETCORE_ENVIRONMENT=Development \
     -e Jwt__Key="replace-with-a-random-string-of-at-least-32-characters" \
     -e ConnectionStrings__Default="Data Source=/app/data/ordersystem.db" \
     -v ordersystem_data:/app/data \
     ordersystem-api:latest
   ```

   > **Note**: Swagger UI (`/swagger`) is enabled only when `ASPNETCORE_ENVIRONMENT=Development`. For production deployments, set `ASPNETCORE_ENVIRONMENT=Production` and provide a strong random `Jwt__Key` (at least 32 characters).

---

## 4. Run with Docker Compose (Optional)

Create `docker-compose.yml` in the solution root (`OrderSystem/`):

```yaml
services:
  api:
    build:
      context: .
      dockerfile: Dockerfile
    container_name: ordersystem-api
    ports:
      - "8080:8080"
    environment:
      ASPNETCORE_ENVIRONMENT: Development
      Jwt__Key: "replace-with-a-random-string-of-at-least-32-characters"
      ConnectionStrings__Default: "Data Source=/app/data/ordersystem.db"
    volumes:
      - ordersystem_data:/app/data
    restart: unless-stopped

volumes:
  ordersystem_data:
```

Start and stop with:
```bash
docker compose up -d --build
docker compose logs -f api
docker compose down
```

---

## 5. Verify the Running Container

Once running, the API is available at `http://localhost:8080` (and Swagger UI at `http://localhost:8080/swagger` when `ASPNETCORE_ENVIRONMENT=Development`):

```bash
curl -X POST http://localhost:8080/auth/login \
  -H "Content-Type: application/json" \
  -d "{\"email\":\"customer@example.com\",\"password\":\"Customer@123\"}"
```

### Useful Container Commands
- **View logs**: `docker logs -f ordersystem-api`
- **Stop & remove container** (keeps SQLite volume): `docker rm -f ordersystem-api`
- **Reset database** (deletes volume): `docker volume rm ordersystem_data`

