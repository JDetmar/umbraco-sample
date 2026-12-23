# Throwaway: a stand-in for an agent sandbox image, plus a container engine.
FROM mcr.microsoft.com/dotnet/sdk:10.0.405 AS sdk
FROM node:26.13.1-bookworm
RUN apt-get update && apt-get install -y --no-install-recommends jq ca-certificates curl libicu72 python3 sudo iptables uidmap fuse-overlayfs slirp4netns podman \
 && curl -fsSL https://download.docker.com/linux/debian/gpg -o /usr/share/keyrings/docker.asc \
 && echo "deb [arch=amd64 signed-by=/usr/share/keyrings/docker.asc] https://download.docker.com/linux/debian bookworm stable" > /etc/apt/sources.list.d/docker.list \
 && apt-get update && apt-get install -y --no-install-recommends docker-ce docker-ce-cli containerd.io docker-buildx-plugin
COPY --from=sdk /usr/share/dotnet /usr/share/dotnet
COPY --chmod=0755 start-docker /usr/local/bin/start-docker
RUN ln -s /usr/share/dotnet/dotnet /usr/local/bin/dotnet \
 && echo 'node ALL=(root) NOPASSWD: /usr/local/bin/start-docker' > /etc/sudoers.d/docker \
 && usermod -aG docker node && echo 'node:100000:65536' > /etc/subuid && echo 'node:100000:65536' > /etc/subgid \
 && mkdir -p /workspace && chown node:node /workspace
ENV DOTNET_ROOT=/usr/share/dotnet DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
USER node
ENV HOME=/home/node
WORKDIR /workspace
