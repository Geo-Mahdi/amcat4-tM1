# Bundled software

| Software | Version | Licence | Source |
| --- | --- | --- | --- |
| AmCAT 4 (server and web app) | 4.2.11 | AGPL-3.0 (repository LICENSE; `pyproject.toml` says MIT) | <https://github.com/ccs-amsterdam/amcat4> |
| Elasticsearch, with bundled OpenJDK | 8.18.4 | Elastic License 2.0, SSPL or AGPL-3.0 (choice); OpenJDK GPL-2.0 with classpath exception | <https://www.elastic.co/downloads/elasticsearch> |
| Python (embeddable) | 3.12.10 | PSF License | <https://www.python.org> |
| Python packages | as pinned in AmCAT's `uv.lock` | various permissive licences | see `runtime/python/Lib/site-packages/*.dist-info` |
| python-magic-bin (includes libmagic) | 0.4.14 | MIT / BSD | <https://pypi.org/project/python-magic-bin/> |
| Caddy | 2.10.2 | Apache-2.0 | <https://caddyserver.com> |
| Linux engine: Debian 12, Docker Engine, containerd, compose plugin | Debian bookworm; Docker 29.10 | various (DFSG); Apache-2.0 | <https://www.debian.org>, <https://docs.docker.com/engine/> |
| NSIS (builds the setup) | 3.09 | zlib/libpng | <https://nsis.sourceforge.io> |

Check the redistribution terms, especially for Elasticsearch, before a public release.
