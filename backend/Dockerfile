FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY LeaveManagement.API/LeaveManagement.API.csproj LeaveManagement.API/
RUN dotnet restore LeaveManagement.API/LeaveManagement.API.csproj

COPY LeaveManagement.API/ LeaveManagement.API/
RUN dotnet publish LeaveManagement.API/LeaveManagement.API.csproj -c Release -o /app/publish /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app

RUN apt-get update \
    && apt-get install -y --no-install-recommends curl \
    && rm -rf /var/lib/apt/lists/*

ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080

COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "LeaveManagement.API.dll"]
