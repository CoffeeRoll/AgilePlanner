# Token storage

> **Status:** Design - Not built. A plan, with one decision left to the reader (section 6).

Moving the access and refresh tokens out of `localStorage`, so that a hostile frontend plugin
cannot take a user's session.

## The problem

`auth.ts` keeps both tokens in `localStorage`. A frontend plugin is an ES module imported into the
app's own origin (`Specs/FrontendPlugins.md`), so it can read them:

```ts
JSON.parse(localStorage.getItem("agileplanner.tokens"))
```

That yields the **refresh** token as well as the access token. An access token expires in minutes;
a refresh token is a long-lived credential that can mint new access tokens from anywhere, including
a server the user has never heard of. A plugin that exfiltrates one has the user's session until it
is revoked, and nothing in the app would show that it happened.

This is the asymmetry recorded as A2 in `Specs/CodeQualityReview.md`. A plugin's **backend** half is
capability-gated and provably cannot exceed the acting user's rights. Its **frontend** half has no
boundary at all and can take the user's credentials outright. Recommendation 1 from that item -
saying so plainly in the docs and the install UI - is done. This is recommendation 2, and it is the
one that reduces the blast radius rather than describing it.

It is worth being precise about what this does and does not fix. A frontend plugin remains trusted
code: it can still call the API as the signed-in user for as long as the page is open. What changes
is that it can no longer walk away with a credential that outlives the tab.

## What is there now

The app uses Keycloak's **direct grant** (Resource Owner Password Credentials): it shows its own
login form and posts the username and password to Keycloak's token endpoint, reached same-origin
through the web container's `/auth` proxy.

| | Today |
| --- | --- |
| Login | `POST /auth/.../token`, `grant_type=password`, public client |
| Access token | `localStorage`, read by `auth.ts` on every request |
| Refresh token | `localStorage`, used by a proactive timer ~1 minute before expiry |
| Logout | `POST /auth/.../logout` with the refresh token |
| Who talks to Keycloak | The browser, directly (via the proxy) |

The important structural fact: **no server-side component of AgilePlanner is in the token path
today.** The SPA holds the credentials and talks to Keycloak itself. That is why this change is
more than an edit to `auth.ts`.

## The shape of the fix

Two halves, and only the second is hard.

1. **Access token in memory.** A module-level variable in `auth.ts` instead of `localStorage`. Lost
   on reload, which is fine: it is re-obtained from the refresh token.
2. **Refresh token in an `HttpOnly` cookie.** JavaScript cannot read an `HttpOnly` cookie, which is
   the entire point - but JavaScript also cannot *set* one. Only a server can, via `Set-Cookie`.
   AgilePlanner therefore needs a server-side endpoint in the token path, which it does not have.

### Why not just stop storing the refresh token

Considered and rejected. Keeping the access token in memory and discarding the refresh token
entirely would mean the user is signed out on every page reload, and reload is not rare: it is how
people recover from anything. The refresh token exists to avoid that, and removing the feature to
secure it is not a trade anyone would take.

## The work

### 1. A token endpoint in the API

Three routes on a new `AuthController`, all of which proxy to Keycloak server-side and never return
the refresh token to the browser:

| Route | Does |
| --- | --- |
| `POST /api/v1/auth/login` | Exchanges credentials with Keycloak; returns the access token in the body and sets the refresh token as an `HttpOnly` cookie |
| `POST /api/v1/auth/refresh` | Reads the cookie, exchanges it, returns a new access token and rotates the cookie |
| `POST /api/v1/auth/logout` | Revokes at Keycloak and clears the cookie |

Cookie attributes: `HttpOnly`, `Secure`, `SameSite=Strict`, `Path=/api/v1/auth`. The narrow path
matters - it means the cookie is not attached to ordinary API calls, so it is not exposed to CSRF
on any endpoint except the three that need it.

`SameSite=Strict` is available precisely because the SPA is same-origin with the API in every
deployed topology (this is the same fact that let A3 close CORS). A deployment that hosts the SPA
elsewhere cannot use `Strict`, which is a constraint to state rather than discover.

### 2. `auth.ts` stops touching storage

The access token becomes a module variable; `loadTokens`/`setTokens` lose their persistence. The
existing proactive-refresh timer keeps its shape, but calls `/api/v1/auth/refresh` with
`credentials: "include"` instead of posting a token it holds.

On startup, the app calls `refresh` once: a valid cookie yields an access token and the user is
signed in, and a missing or rejected one means the login form. That replaces "read the token from
storage" as the way a returning user is recognised.

### 3. Keycloak client configuration

The SPA client can stop being a public client used from the browser, because the browser no longer
talks to Keycloak. A **confidential** client with a secret held by the API is the stronger end
state, and the identity provisioner already knows how to create confidential clients (it makes four
for the companion services).

This is the step that interacts with `Specs/FederatedIdentity.md` and with the audience work from
A1: the API becomes both an audience and a client, which is a supported arrangement but one to get
explicitly right rather than by default.

### 4. The `/auth` proxy

Once nothing in the browser calls Keycloak directly, the web container's `/auth` proxy can go. It
should go: leaving a path that forwards arbitrary requests to the identity provider, after the
reason for it has been removed, is a hole nobody is maintaining.

## What this costs

- **Every signed-in session is invalidated** on deploy. Tokens in `localStorage` are not migrated -
  there is nowhere to migrate them to. Everyone signs in again once. Acceptable, and worth saying
  in release notes rather than letting people discover.
- **The API joins the login path.** It is currently possible to sign in while the API is down (and
  then do nothing useful). After this, it is not. That is a fair trade but it is a real change to
  the failure surface.
- **Two round trips on startup** instead of a synchronous storage read.

## What it does not fix

A frontend plugin still runs in the app's origin with the user's session. It can call the API as
them while the page is open, read the DOM, and read the in-memory access token if it works at it -
an in-memory variable is not a security boundary against code running in the same realm, it is a
smaller and shorter-lived target.

The boundary that would actually contain a frontend plugin is isolation (an iframe or a worker),
which `Specs/CodeQualityReview.md` A2 already assesses as incompatible with the SDK's design: one
registry, host components shared by reference. That remains true. This item buys a meaningful
reduction in blast radius; it does not turn a trusted plugin into an untrusted one, and the docs
should keep saying so.

A Content Security Policy restricting where plugin bundles may load from (A2 recommendation 3) is
complementary and independent of this.

## 6. The decision left open

**Keep the direct grant, or move to authorization code with PKCE?**

This plan assumes the direct grant is kept and proxied, because it is the smaller change and
preserves the app's own login form. But the direct grant is deprecated in OAuth 2.1, and if the
login flow is being rebuilt anyway, doing it once is cheaper than doing it twice.

| | Proxy the direct grant | Authorization code + PKCE |
| --- | --- | --- |
| Login UI | Stays AgilePlanner's own form | Redirects to Keycloak's page |
| Password handling | The API sees it in the request | Never reaches AgilePlanner |
| Standards | Deprecated in OAuth 2.1 | The current recommendation |
| Work | The three routes above | Those, plus redirect/callback handling, plus theming Keycloak's login page if the branding matters |
| Companion SSO | Unchanged | Unchanged (they already redirect) |

The second is better and is where this ends up eventually. The first is what this spec plans,
because it is separable: the cookie work is identical either way, and the flow can change later
without revisiting the storage decision.

**Recommendation: do the cookie work first, on the direct grant, and treat the PKCE move as its own
change.** The security benefit lands sooner, and the two changes fail in different ways - mixing
them means a login problem after deploy has two candidate causes.

## Related

- `Specs/CodeQualityReview.md` A2 - the finding, and recommendations 1 and 3
- `Specs/FrontendPlugins.md` - why a plugin runs in the app's origin
- `Specs/FederatedIdentity.md` - realm topology this interacts with
