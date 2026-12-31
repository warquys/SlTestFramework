# What the tests need on Linux, without any file of the game: "sltest install" downloads the server into /sltest.
# docker build -t sltest Docker
ARG DOTNET_VERSION=10.0
FROM mcr.microsoft.com/dotnet/sdk:${DOTNET_VERSION}

# 32-bit libraries: SteamCMD.
RUN apt-get update \
    && apt-get install -y --no-install-recommends ca-certificates lib32gcc-s1 lib32stdc++6 \
    && rm -rf /var/lib/apt/lists/*

# Any user can run it (docker run --user): the files it writes in the mounted folders then belong to that user.
ENV HOME=/home/sltest SLTEST_HOME=/sltest DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
RUN mkdir -p /home/sltest /sltest && chmod 777 /home/sltest /sltest

WORKDIR /work
