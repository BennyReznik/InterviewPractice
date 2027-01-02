# Monaco, the editor from VS Code, is copied in so the app works offline.
FROM node:24-alpine AS monaco
WORKDIR /m
RUN npm pack monaco-editor@0.52.2 && tar xzf monaco-editor-0.52.2.tgz

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY src/Practice.csproj ./
# packages/ is optional: NuGet packages for a computer where the build can't download them (see README, "Checks").
COPY package[s] /packages/
RUN dotnet restore $(ls /packages/*.nupkg >/dev/null 2>&1 && echo "--source /packages")
COPY src/ ./
RUN dotnet publish -c Release -o /app --no-restore

# The downloadable version: .NET, the editor, problems and questions in one folder, zipped.
#   docker build --target release --build-arg RID=win-x64 --output dist .
# VERSION sets the program's version, for example to try an update between two builds (releases set it from the tag).
# RID: win-x64 or linux-x64. macOS zips are built on a Mac by .github/workflows/release.yml, which signs them.
FROM build AS publish-release
ARG RID=win-x64
ARG VERSION=1.0.0
RUN apt-get update && apt-get install -y --no-install-recommends zip && rm -rf /var/lib/apt/lists/*
RUN dotnet publish Practice.csproj -c Release -r $RID --self-contained -p:Version=$VERSION -o /out/InterviewPractice
COPY --from=monaco /m/package/min/vs /out/InterviewPractice/wwwroot/vs
COPY --from=monaco /m/package/LICENSE /out/InterviewPractice/wwwroot/vs/LICENSE
COPY problems/ /out/InterviewPractice/problems/
COPY questions/ /out/InterviewPractice/questions/
COPY verify/*.reference.passed.cs verify/*.reference.passed.js verify/*.way-* /out/InterviewPractice/solutions/
COPY README.md AGENTS.md /out/InterviewPractice/
RUN cd /out && zip -qry InterviewPractice-$RID.zip InterviewPractice

FROM scratch AS release
COPY --from=publish-release /out/*.zip /

# Which release and commit this is, for the page's header. docker compose passes the repository's .git folder as
# "gitdir" (see docker-compose.yml), so only this small step sees the history; a plain docker build gets the empty
# stage below instead, and the header shows no version. build.txt: the latest v* tag, commits since it, and the commit ("-" when unknown).
FROM scratch AS gitdir
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS buildinfo
COPY --from=gitdir / /repo.git/
RUN g="git --git-dir=/repo.git"; \
    tag=$($g tag --merged HEAD --sort=-v:refname --list 'v*' 2>/dev/null | head -n 1); \
    commit=$($g rev-parse --short=7 HEAD 2>/dev/null); \
    after=0; if [ -n "$tag" ]; then after=$($g rev-list --count "$tag..HEAD" 2>/dev/null || echo 0); fi; \
    echo "${tag:--} $after ${commit:--}" > /build.txt

# The Docker version (docker compose up). Last, so it's what a plain "docker build" makes.
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS app
WORKDIR /app
COPY --from=build /app ./
COPY --from=monaco /m/package/min/vs ./wwwroot/vs
COPY --from=monaco /m/package/LICENSE ./wwwroot/vs/LICENSE
COPY problems/ ./problems/
COPY questions/ ./questions/
# The reference solutions, for the simulation, and the other ways to solve each problem.
COPY verify/*.reference.passed.cs verify/*.reference.passed.js verify/*.way-* ./solutions/
COPY --from=buildinfo /build.txt ./build.txt
ENV ASPNETCORE_HTTP_PORTS=8080 DOTNET_EnableDiagnostics=0
# Settles the work folder's owner for the site, then runs the app (see the script).
COPY --chmod=755 docker-entrypoint.sh /usr/local/bin/
USER $APP_UID
ENTRYPOINT ["docker-entrypoint.sh"]
