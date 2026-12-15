FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY src/GigGate.Api/GigGate.Api.csproj src/GigGate.Api/
RUN dotnet restore src/GigGate.Api/GigGate.Api.csproj
COPY src/GigGate.Api/ src/GigGate.Api/
RUN dotnet publish src/GigGate.Api/GigGate.Api.csproj --configuration Release --no-restore --output /app/publish

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "GigGate.Api.dll"]
