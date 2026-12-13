# Build stage
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY src/UaeEInvoice.Api/UaeEInvoice.Api.csproj src/UaeEInvoice.Api/
RUN dotnet restore src/UaeEInvoice.Api/UaeEInvoice.Api.csproj
COPY src/ src/
RUN dotnet publish src/UaeEInvoice.Api/UaeEInvoice.Api.csproj -c Release -o /app --no-restore

# Runtime stage
FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "UaeEInvoice.Api.dll"]
