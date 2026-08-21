# The chart moved

`charts/agileplanner` now lives at **`AgilePlanner.Charts/agileplanner`**, at the workspace root
beside `AgilePlanner.Deployments`.

It moved to grow: the chart here deployed the core services only, and the one there is becoming the
whole stack — Gitea, Wiki.js, Jenkins, Mattermost, ArtifactKeeper and an optional Cloudflare
Tunnel — so that `helm install` gives what `install.sh --with all` gives.

See [Specs/ChartDeployment.md](../Specs/ChartDeployment.md) for the design, and
[Specs/Deployments.md](../Specs/Deployments.md) for how the deployment options relate.

Nothing was rewritten. The templates are the same ones, regrouped under `templates/core/`, with the
Keycloak URL handling, startup ordering, generate-once secrets and TCP health probes intact — those
were paid for once and are not worth re-earning.
