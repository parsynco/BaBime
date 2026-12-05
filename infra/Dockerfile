FROM node:22-alpine AS web-build
WORKDIR /src
RUN corepack enable && corepack prepare pnpm@11.5.2 --activate
COPY web ./web
COPY src/InsuHub.Core ./src/InsuHub.Core
RUN pnpm --dir web install --frozen-lockfile \
    && pnpm --dir web build

FROM mcr.microsoft.com/dotnet/sdk:9.0 AS dotnet-build
WORKDIR /src
COPY global.json Directory.Build.props ./
COPY src ./src
RUN dotnet restore src/InsuHub.Core/InsuHub.Core.csproj
COPY --from=web-build /src/src/InsuHub.Core/wwwroot ./src/InsuHub.Core/wwwroot
RUN dotnet publish src/InsuHub.Core/InsuHub.Core.csproj \
    -c Release \
    -o /app/publish \
    --no-restore \
    /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:9.0 AS runtime
WORKDIR /app
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
COPY --from=dotnet-build /app/publish ./
USER app
ENTRYPOINT ["dotnet", "InsuHub.Core.dll"]
