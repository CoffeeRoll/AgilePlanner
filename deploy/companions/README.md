# Companion setup scripts

One-shot scripts that configure a companion service for AgilePlanner: create the SSO client,
create the admin account, enable the auth strategy.

They live here, beside the compose fragments that run them, because they are **deployment glue**
rather than part of a plugin. `deploy/` owns how this stack is assembled; the plugins repository
owns the plugin and the companion's Dockerfile. Keeping them here is what lets a checkout of the
core repository deploy on its own — they used to be mounted from a sibling checkout of the plugins
repository, and an upgrade from a machine that had only this repo failed with `path ... not found`.

Each is mounted into a small generic image (curl or alpine) by its compose fragment.
