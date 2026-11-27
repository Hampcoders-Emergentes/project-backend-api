# ElectroLink API - production image (Railway builds this Dockerfile; see railway.json).
FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
ARG BUILD_CONFIGURATION=Release
WORKDIR /src
COPY Hampcoders.Electrolink.API.csproj .
RUN dotnet restore "Hampcoders.Electrolink.API.csproj"
COPY . .
RUN dotnet publish "Hampcoders.Electrolink.API.csproj" -c $BUILD_CONFIGURATION -o /app/publish /p:UseAppHost=false --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:11.0 AS final
WORKDIR /app
# Railway injects PORT (Program.cs binds to it); 8080 is the fallback for plain "docker run".
ENV ASPNETCORE_ENVIRONMENT=Production \
    ASPNETCORE_HTTP_PORTS=8080 \
    DOTNET_RUNNING_IN_CONTAINER=true
EXPOSE 8080
COPY --from=build /app/publish .
# Non-root user shipped with the official .NET images.
USER $APP_UID
ENTRYPOINT ["dotnet", "Hampcoders.Electrolink.API.dll"]
