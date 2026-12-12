FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY Locus.Api/Locus.Api.csproj Locus.Api/
RUN dotnet restore Locus.Api/Locus.Api.csproj

COPY Locus.Api/ Locus.Api/
RUN dotnet publish Locus.Api/Locus.Api.csproj -c Release -o /app/publish /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app

COPY --from=build /app/publish .
EXPOSE 8080

ENTRYPOINT ["sh", "-c", "exec dotnet Locus.Api.dll --urls http://0.0.0.0:${PORT:-8080}"]
