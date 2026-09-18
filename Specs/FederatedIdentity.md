# Federated identity

> **Status:** Partial - Part 1 (seeding made optional) done. Part 2 (OpenLDAP) is designed and gated.

## Status

Design. No code changed. Written against the deployment as it stands after
[ChartDeployment.md](ChartDeployment.md) phase 4.

This started as "move the demo users into OpenLDAP so the deployment looks realistic". Writing it
surfaced something more useful, and the recommendation changed:

> **Do not ship a directory. Fix the fact that users who come from one are second-class today.**

A bundled OpenLDAP demonstrates a Keycloak feature, not an AgilePlanner one — the app only ever
sees OIDC tokens, and nothing in the API, the SPA or any companion would change. Meanwhile the
deployment a real organisation wants is already reachable: `keycloak.deploy: false` plus
`keycloak.url`, pointed at the Keycloak they already run, federating the AD they already have.

What is *not* reachable today is that deployment working properly, because the provisioner assumes
it created every user. That is the work worth doing, it is small, and it serves every real install
rather than a demo. OpenLDAP survives here as an explicitly optional component behind it — see
[Part 2](#part-2--openldap-as-an-optional-demo-component) — because there is one audience it
genuinely serves.

## What is true today

Stated precisely, because most of what the provisioner does is not user management and must survive
any change here.

`AgilePlanner.IdentityProvisioner` runs once as a hook Job and does seven things:

| # | What | Correct against a federated realm? |
|---|---|---|
| 1 | Creates the realm; permits unmanaged user attributes | Yes |
| 2 | Creates the client scope, the web client, the SPA client | Yes |
| 3 | Creates five confidential companion clients | Yes |
| 4 | Creates the realm role `admin` | Yes |
| 5 | **Creates the admin user unconditionally**, optionally `member` / `alice` / `bob`, assigns `admin` | **No** |
| 6 | Computes per-user companion attributes and backfills them across the realm | Yes, and load-bearing |
| 7 | Seeds an application-user row for each user it created | Redundant — see below |

Three things established by reading the code rather than assumed:

- **The API already provisions its own user rows just in time.** `ProjectMemberService` resolves the
  caller by `sub`, falls back to matching an existing row by username or email and adopting the
  subject, and otherwise inserts a row from the token's claims — logging "Provisioned an application
  profile ... on first sign-in". A user who exists only in an external directory therefore gets an
  application identity on their first API call. Step 7 is belt-and-braces, not the mechanism.
- **System-admin is only a realm role.** `SystemAdmin` parses `realm_access.roles` for `admin`.
  Nothing in the app knows how a user came to hold it, so a role granted through a directory group
  is indistinguishable from one assigned by hand. No app change is needed for group-driven admins.
- **The Keycloak master admin is a separate local account** in the `master` realm, with its own
  generated password. Federation applies per-realm, so it is unaffected by anything below and remains
  the recovery path.

## Part 1 — make federated users first-class

This is the work that matters, and none of it requires a directory to be shipped.

### 1a. User seeding must be optional

The provisioner creates `identity.adminUser` unconditionally. Pointed at a realm whose users come
from a directory, that creates a *local* user shadowing a real one — same username, different
subject, different application row. `SeedMemberUsers` already gates the member accounts; the admin
account has no equivalent.

Add one switch (`identity.seedUsers`, or equivalent) covering the admin user as well. Default it on,
so the bundled-Keycloak demo is unchanged; turn it off when the realm is backed by anything else.

Everything else the provisioner does — realm, clients, scope, role, attribute backfill — still runs.
That distinction is the whole point: **the provisioner is not a user seeder that also makes clients;
it is a realm configurator that currently also seeds users.**

### 1b. The companion attributes must work for users nobody seeded

This is the latent bug, and it is the reason this document exists.

One per-user attribute is computed by the provisioner:

- `gitea_username` — the username, except `admin`, which Gitea reserves for its own routes.

> Until August 2026 there were three. Two of them (`mattermost_id`, a FNV-1a hash standing in for the
> numeric id Mattermost's GitLab-style SSO demanded, and `mattermost_username`) went when Mattermost
> was removed — see the note at the end of this document. The mechanism below is unchanged; it simply
> has less to do.

`BackfillCompanionAttributesAsync` exists precisely because a user created outside the provisioner
has none of them, authenticates successfully, and is then rejected by the companion when it tries to
provision them an account.

Today that path is barely exercised: the provisioner creates everyone, so the backfill mostly has
nothing to do. Against a federated realm, *every* user arrives that way and the backfill becomes the
only thing standing between a directory user and a companion that cannot provision them.

Two things follow:

1. **Verify the backfill actually works against users the provisioner did not create.**
   **MEASURED — it does.** A user (`ldap-sim`) was created directly through the Keycloak admin API,
   confirmed to have no attributes, and the provisioner re-run. It came back with all three
   attributes that existed at the time, the computed ones included. The test user was then removed.
   (Two of the three went with Mattermost afterwards; the result stands for the mechanism.)

   **What this does NOT prove**, and it matters: the user was created *locally in Keycloak*, not
   imported from a federation provider. The open question was always narrower — whether Keycloak
   permits writing an *unmapped local attribute* on a user whose storage is an LDAP provider in
   `READ_ONLY` mode. Local users have no such constraint, so this result rules out a bug in the
   backfill itself and leaves the federation-specific question untouched. It can only be settled
   with a real provider attached, which is phase 5.
2. **Decide what happens for a user who appears *after* the last provisioner run.** The backfill is a
   Job that runs at deploy time; someone added to the directory on Tuesday has no attributes until
   the next upgrade. Options: accept it and document the re-run; move the computation into a Keycloak
   protocol mapper so it happens at token time; or have the API tolerate a missing attribute. The
   third is not available — the claims are consumed by the companion, not by us.

   **Decided for now: accept and document.** The README states the timing and the remedy (re-run the
   provisioner after onboarding). A protocol mapper is the better answer and remains open — it moves
   the computation to token time and removes the staleness window entirely — but it is a Keycloak
   scripting feature with its own deployment constraints, and it is not worth taking on before a
   federated realm exists to need it.

**This item is worth doing whether or not a directory is ever shipped**, because it is already broken
for anyone federating their own.

### 1c. Document federating an existing directory

A values-level how-to rather than a component: point `keycloak.url` / `keycloak.internalUrl` at an
existing Keycloak, set `keycloak.deploy: false` and `identity.seedUsers: false`, and note that the
realm still needs the clients the provisioner creates — so it should still run, against admin
credentials for that Keycloak.

Worth stating plainly in the deployment README: **AgilePlanner does not care where users come from.**
It reads OIDC claims. Anything Keycloak can federate — AD, LDAP, SAML, another OIDC provider —
works, and the only integration-specific requirement is the attribute question in 1b.

## Part 2 — OpenLDAP as an optional demo component

Recommended **only** if there is an audience that needs to *see* federation working rather than read
that it does — an enterprise evaluator asking "will this work with our AD?" is answered far better by
a running example than by documentation. If that audience is real, this is worth building. If it is
not, Part 1 alone delivers the realism and this section should stay unbuilt.

If it is built: **off by default**, and never the identity story the charts lead with.

### The directory

One OpenLDAP deployment, one replica, a PVC, and a seed LDIF:

```
dc=agileplanner,dc=local
  ou=people
    uid=admin       cn, sn, mail, userPassword
    uid=member
    uid=alice
    uid=bob
  ou=groups
    cn=agileplanner-admins    groupOfNames, member: uid=admin,ou=people,...
    cn=agileplanner-users     the other three
```

**All four users live here and the realm defines none.** No local break-glass account: the Keycloak
master admin is a separate local account in another realm, so an administrator can always sign into
the console and add a temporary user if federation breaks. That escape hatch was verified, not
assumed.

**The seeding trap, which this deployment has been bitten by once already.** OpenLDAP images
generally apply a bootstrap LDIF *only on a first start with an empty data directory* — the same
behaviour that made `create-db.sh` necessary for the companion databases (ChartDeployment.md phase
3). A volume that already exists silently ignores the file, so a user added later never appears and
nothing reports a problem. Seed with an **idempotent Job** running `ldapadd` and tolerating "already
exists" (LDAP result 68), not with a bootstrap file alone.

### Keycloak federation

The provisioner gains one capability: create an LDAP user-federation component in the realm through
the admin API, idempotently, exactly as it already ensures clients.

| Setting | Value | Why |
|---|---|---|
| `vendor` | `other` | OpenLDAP |
| `connectionUrl` | `ldap://RELEASE-openldap:389` | In-cluster, plain LDAP inside the cluster |
| `usersDn` | `ou=people,dc=agileplanner,dc=local` | |
| `bindDn` / `bindCredential` | directory admin DN and a generated password | New key in the existing Secret, same generate-once mechanism |
| `usernameLDAPAttribute` | `uid` | |
| `rdnLDAPAttribute` | `uid` | |
| `uuidLDAPAttribute` | `entryUUID` | Stable across renames — see failure modes |
| `userObjectClasses` | `inetOrgPerson, organizationalPerson` | |
| `importEnabled` | `true` | Required by 1b — local attribute storage |
| `editMode` | `READ_ONLY` | The directory is authoritative |

### Roles from groups

A `group-ldap-mapper` imports `ou=groups`, and the Keycloak group `agileplanner-admins` is granted
the realm role `admin` as a group role mapping. Admin-ness then follows directory membership: adding
someone to a group in LDAP makes them a system administrator in AgilePlanner with nothing to do in
Keycloak. The provisioner already creates the role; it additionally creates the mapper and the
binding, both idempotent ensures.

## Ordering and failure modes

Hook ordering, in the existing weight scheme, if Part 2 is built:

```
-10  companion scripts ConfigMap
  5  migrations
  6  companion databases
  8  OpenLDAP seed Job          (new — needs the directory Service answering)
 10  identity provisioner        (creates federation; must follow the seed)
 14  companion setup Jobs
```

The provisioner must not configure federation before the directory answers, or the first sync finds
an empty tree. It should poll LDAP the way it already polls Keycloak.

- **The directory becomes a single point of failure for login.** Today a Keycloak outage does that;
  afterwards either does. Acceptable for a demo, worth saying out loud in the notes.
- **The master admin remains the recovery path** — see above.
- **Renames.** `uuidLDAPAttribute: entryUUID` keeps Keycloak's subject stable across a username
  change, which keeps the application row attached. Using `uid` would silently produce a second
  application profile on rename.
- **Attributes lag the directory.** Per 1b, a user added between deploys has no companion attributes
  until the provisioner runs again.

## What changes, by repository

| Repository | Part | Change |
|---|---|---|
| `AgilePlanner` (provisioner) | 1 | Make user seeding conditional, including the admin user. Verify and, if needed, fix the attribute backfill for users it did not create. |
| `AgilePlanner.Charts` | 1 | `identity.seedUsers` value; README section on federating an existing directory. |
| `AgilePlanner` (provisioner) | 2 | Ensure the federation component, the group mapper, the group-to-role binding. |
| `AgilePlanner.Charts` | 2 | An `openldap` component — Deployment, Service, PVC, Secret, seed Job, LDIF ConfigMap — off by default. |
| `AgilePlanner.Deployments` | 2 | The same, as a compose service, for parity. |

No change to the API, the SPA, or any companion, in either part.

## Phasing

| Phase | Part | Deliverable | State |
|---|---|---|---|
| 1 | 1 | `identity.seedUsers`, defaulted on. Nothing else changes. | **Done** |
| 2 | 1 | Backfill verified against a user created directly in Keycloak; decision recorded on the added-later case. | **Done** |
| 3 | 1 | README section on federating an existing directory. **Part 1 complete — the realistic deployment now works.** | **Done** |
| 4 | 2 | OpenLDAP deployed and seeded, verified with `ldapsearch`. Nothing consumes it. |
| 5 | 2 | Federation component; LDAP users sign in; realm users still seeded. |
| 6 | 2 | Group mapper and role binding; admin-ness from the directory. |
| 7 | 2 | `identity.seedUsers: false` in the demo values; the realm defines no users. |

Phases 1–3 are worth doing regardless. Phases 4–7 only if the evaluator audience justifies them, and
phase 2 must be settled before phase 7 — by then the realm has no local users and the directory is
the only source.

## Open questions

1. **Is the evaluator audience real?** This decides whether Part 2 is built at all. Part 1 does not
   depend on the answer.
2. **Attributes for users added after the last deploy** (1b). Accept a re-run, move to a protocol
   mapper, or something else. Worth deciding before phase 7, and it applies to any federated realm —
   not only a bundled one.
3. **Same demo credentials?** Move `admin` / `Admin123!` and `member` / `alice` / `bob` into the LDIF
   unchanged, or change them while they are moving anyway?
4. **Which chart?** Identity belongs with `agileplanner-core` (off by default) since Keycloak lives
   there — but a bundled directory is arguably a companion, and companions live in
   `agileplanner-full`.
5. **`READ_ONLY` or writable?** Read-only makes the directory authoritative and blocks password
   changes through Keycloak; writable allows them and lets Keycloak modify the directory. Demo
   realism argues one way, usability the other.
6. **Passwords in the LDIF.** Pre-hashed (`{SSHA}`) or plaintext for legibility? Plaintext in a
   ConfigMap is readable by anyone who can read the namespace, which for known demo credentials may
   be fine — but it should be a decision rather than a default.
7. **Compose parity now or later?** It could lag the chart by several phases without harm.

## Settled

- **No local break-glass user in the realm** when Part 2 lands. The Keycloak master admin is a
  separate local account in another realm and remains the recovery path — verified against the
  running deployment, not assumed.

## Note: Mattermost removed (August 2026)

Mattermost was the origin of most of the awkwardness this document describes, and it has been
removed from the app, the charts and the compose bundle. Its Team Edition SSO is a GitLab-style
OAuth provider requiring a numeric user id, which Keycloak has no equivalent for — so the
provisioner computed one per user, stored it as a realm attribute, and needed the backfill to reach
users it had not created. Five workarounds in total, all identity-related, for one companion.

What this changes here:

- `mattermost_id` and `mattermost_username` are gone. `gitea_username` remains, and with it the
  backfill and the realm's unmanaged-attributes setting — both are still required, just for one
  attribute instead of three.
- The staleness window (a user added between deploys has no attributes until the provisioner runs
  again) still exists, but its consequence is now milder: Gitea account provisioning rather than a
  chat login that fails after authenticating.
- The argument in Part 2 that "the awkwardness is Mattermost-specific, not inherent to federating
  companions" is no longer hypothetical. With Mattermost gone, every remaining companion federates
  through ordinary OIDC.
