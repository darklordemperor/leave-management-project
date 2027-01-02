FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Only the project files first, so that Docker restores again only when they change
COPY LeaveManagement.API/LeaveManagement.API.csproj LeaveManagement.API/
COPY Modules/Directory.Build.props Modules/
COPY Modules/LeaveManagement.Admin/LeaveManagement.Admin.csproj Modules/LeaveManagement.Admin/
COPY Modules/LeaveManagement.Identity/LeaveManagement.Identity.csproj Modules/LeaveManagement.Identity/
COPY Modules/LeaveManagement.Leave/LeaveManagement.Leave.csproj Modules/LeaveManagement.Leave/
COPY Modules/LeaveManagement.Notifications/LeaveManagement.Notifications.csproj Modules/LeaveManagement.Notifications/
COPY Modules/LeaveManagement.Shared/LeaveManagement.Shared.csproj Modules/LeaveManagement.Shared/
# Only for this kind of computer: packages also bring files for Windows and macOS
RUN dotnet restore LeaveManagement.API/LeaveManagement.API.csproj --use-current-runtime

COPY LeaveManagement.API/ LeaveManagement.API/
COPY Modules/ Modules/
RUN dotnet publish LeaveManagement.API/LeaveManagement.API.csproj -c Release -o /app/publish \
    --use-current-runtime --self-contained false --no-restore /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app

RUN apt-get update \
    && apt-get upgrade -y \
    && apt-get install -y --no-install-recommends curl \
    && rm -rf /var/lib/apt/lists/*

ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080

COPY --from=build /app/publish .
# A user without rights, which the image brings along (1654)
USER $APP_UID
ENTRYPOINT ["dotnet", "LeaveManagement.API.dll"]
