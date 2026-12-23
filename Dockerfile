# The Salus API, without the web app (Cloudflare Pages serves that).
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /source
COPY global.json ./
COPY src/CravingForecast.Core src/CravingForecast.Core
COPY src/CravingForecast.Api src/CravingForecast.Api
RUN dotnet publish src/CravingForecast.Api -c Release -o /app -p:IncludeWebApp=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
# HTTPS ends at the host's front door; trust what it says about the original request.
ENV ASPNETCORE_FORWARDEDHEADERS_ENABLED=true
USER $APP_UID
# Render says which port to listen on.
CMD ["sh", "-c", "exec dotnet CravingForecast.Api.dll --urls http://0.0.0.0:${PORT:-8080}"]
