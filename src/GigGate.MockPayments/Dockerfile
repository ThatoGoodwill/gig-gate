FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY src/GigGate.MockPayments/GigGate.MockPayments.csproj src/GigGate.MockPayments/
RUN dotnet restore src/GigGate.MockPayments/GigGate.MockPayments.csproj
COPY src/GigGate.MockPayments/ src/GigGate.MockPayments/
RUN dotnet publish src/GigGate.MockPayments/GigGate.MockPayments.csproj --configuration Release --no-restore --output /app/publish

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
ENV ASPNETCORE_URLS=http://+:8081
EXPOSE 8081
COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "GigGate.MockPayments.dll"]
