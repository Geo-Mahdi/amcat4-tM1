# Roadmap and open questions

The full plan (technology choices, licence of Docker Desktop, managed laptops, effort):
<https://claude.ai/artifact/5dDJ8Vr7dCzw92X6ojjAXM>

## Next steps

1. **Test on Windows** with the checklist in [TESTING.md](TESTING.md), then fix what fails.
2. **Code signing**, so SmartScreen and company tools accept the setup: Azure Artifact Signing under VU Amsterdam, or
   the free SignPath Foundation for open-source projects.
3. **Releases**: publish the setup as one file in a GitHub release instead of parts; build it in GitHub Actions.
4. **Updates**: a check for new versions with back up, update and roll back.
5. **Project import** button in the launcher, to restore backups or move projects between routes.
6. **PostgreSQL version of AmCAT**: use the Linux engine for it (ParadeDB `pg_search` has no Windows build), with
   export and import of all projects at the switch.
7. **Smaller download**: drop unused Elasticsearch modules; download the Linux engine only when chosen.

## Open questions

- Licence for this repository (AmCAT itself is AGPL-3.0 in its LICENSE file; its `pyproject.toml` says MIT).
- Where it should live in the end: here, or in the AmCAT team's GitHub organisation.
- Redistribution terms of the bundled Elasticsearch (see [THIRD-PARTY.md](THIRD-PARTY.md)) before a public release.
