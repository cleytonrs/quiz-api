# syntax=docker/dockerfile:1

# ---- Build ----
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Restore first to take advantage of Docker layer caching
COPY src/QuizApp/QuizApp.csproj src/QuizApp/
RUN dotnet restore src/QuizApp/QuizApp.csproj

COPY src/QuizApp/ src/QuizApp/
RUN dotnet publish src/QuizApp/QuizApp.csproj -c Release -o /app/publish --no-restore

# ---- Runtime ----
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app

# The .NET 8+ images listen on port 8080 and run as the non-root "app" user by default
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
USER app

COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "QuizApp.dll"]
