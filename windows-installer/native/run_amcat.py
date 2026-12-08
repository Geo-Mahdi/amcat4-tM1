"""Start the AmCAT server on 127.0.0.1 (used by the Windows launcher instead of `amcat4 run`,
which listens on all network interfaces and would trigger the Windows firewall).
Usage: python run_amcat.py <port>. Settings come from amcat4_* environment variables."""
import asyncio
import logging
import sys

import uvicorn

from amcat4.__main__ import _check_elastic_connection, do_migrate_systemdata

logging.basicConfig(level=logging.INFO, format="%(asctime)s %(levelname)s %(message)s")
port = int(sys.argv[1]) if len(sys.argv) > 1 else 5000
asyncio.run(_check_elastic_connection())
asyncio.run(do_migrate_systemdata())
logging.info("AmCAT server starting on 127.0.0.1:%s", port)
uvicorn.run("amcat4.api:app", host="127.0.0.1", port=port, proxy_headers=True, forwarded_allow_ips="*")
