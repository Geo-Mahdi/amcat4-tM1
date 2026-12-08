# syntax=docker/dockerfile:1
# AmCAT engine: a small Debian Linux for WSL2 with Docker Engine and the AmCAT stack.
# Built on Linux with `docker build`, exported with `docker export` and imported on Windows
# with `wsl --import`. Docker Engine is Apache-2.0; no Docker Desktop is involved.
# Optional build secret "ca" = extra CA bundle for builds behind a TLS-inspecting proxy (not kept in the image).
ARG BASE=debian:bookworm
FROM ${BASE}
ENV DEBIAN_FRONTEND=noninteractive
RUN --mount=type=secret,id=ca,required=false,mode=0444 \
    set -eux; \
    CA=/etc/ssl/certs/ca-certificates.crt; [ -s /run/secrets/ca ] && CA=/run/secrets/ca; \
    apt-get -o Acquire::https::CAInfo=$CA update; \
    apt-get -o Acquire::https::CAInfo=$CA install -y --no-install-recommends \
      systemd systemd-sysv dbus ca-certificates curl gnupg iptables jq procps less; \
    CA=/etc/ssl/certs/ca-certificates.crt; [ -s /run/secrets/ca ] && CA=/run/secrets/ca; \
    install -m 0755 -d /etc/apt/keyrings; \
    curl --cacert $CA -fsSL https://download.docker.com/linux/debian/gpg -o /etc/apt/keyrings/docker.asc; \
    chmod a+r /etc/apt/keyrings/docker.asc; \
    echo "deb [arch=amd64 signed-by=/etc/apt/keyrings/docker.asc] https://download.docker.com/linux/debian bookworm stable" > /etc/apt/sources.list.d/docker.list; \
    apt-get -o Acquire::https::CAInfo=$CA update; \
    apt-get -o Acquire::https::CAInfo=$CA install -y --no-install-recommends \
      docker-ce docker-ce-cli containerd.io docker-compose-plugin; \
    apt-get clean; rm -rf /var/lib/apt/lists/*; \
    update-alternatives --set iptables /usr/sbin/iptables-legacy; \
    update-alternatives --set ip6tables /usr/sbin/ip6tables-legacy; \
    systemctl enable docker.service containerd.service; \
    systemctl mask systemd-networkd-wait-online.service
COPY rootfs/ /
RUN chmod 0755 /usr/local/bin/amcatctl && systemctl enable amcat-sysctl.service \
 && echo "amcat-engine" > /etc/hostname \
 && docker --version && docker compose version
