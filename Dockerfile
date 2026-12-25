# Stage 1: Build Tailwind CSS
FROM public.ecr.aws/docker/library/node:22-alpine AS css-build
WORKDIR /src
COPY package*.json ./
RUN npm ci
COPY . .
RUN npm run css:build

# Stage 2: Build & Publish .NET App
FROM mcr.microsoft.com/dotnet/sdk:11.0.100 AS build
WORKDIR /src

# Copy solution and project definitions for optimized layer caching
COPY global.json ./
COPY JASIntStoreManagement.sln .
COPY JASIntStoreManagement/JASIntStoreManagement.csproj JASIntStoreManagement/
COPY JASIntStoreManagement.Client/JASIntStoreManagement.Client.csproj JASIntStoreManagement.Client/
COPY JASIntStoreManagement.Shared/JASIntStoreManagement.Shared.csproj JASIntStoreManagement.Shared/
COPY tests/JASIntStoreManagement.Tests.Unit/JASIntStoreManagement.Tests.Unit.csproj tests/JASIntStoreManagement.Tests.Unit/
COPY tests/JASIntStoreManagement.Tests.Integration/JASIntStoreManagement.Tests.Integration.csproj tests/JASIntStoreManagement.Tests.Integration/

RUN dotnet restore "JASIntStoreManagement/JASIntStoreManagement.csproj"

# Copy all source files
COPY . .
# Overwrite tailwind.css with the freshly compiled output
COPY --from=css-build /src/JASIntStoreManagement/wwwroot/tailwind.css ./JASIntStoreManagement/wwwroot/tailwind.css

WORKDIR "/src/JASIntStoreManagement"
RUN dotnet publish "JASIntStoreManagement.csproj" -c Release -o /app/publish /p:UseAppHost=false

# Stage 3: Runtime
FROM mcr.microsoft.com/dotnet/aspnet:11.0 AS final
WORKDIR /app

EXPOSE 8080
ENV ASPNETCORE_URLS=http://+:8080 \
    ASPNETCORE_FORWARDEDHEADERS_ENABLED=true \
    AUTO_MIGRATE=true

COPY --from=build /app/publish .

ENTRYPOINT ["dotnet", "JASIntStoreManagement.dll"]
