{{/* Base name, overridable. */}}
{{- define "agileplanner.name" -}}
{{- default .Chart.Name .Values.nameOverride | trunc 63 | trimSuffix "-" -}}
{{- end -}}

{{- define "agileplanner.fullname" -}}
{{- if .Values.fullnameOverride -}}
{{- .Values.fullnameOverride | trunc 63 | trimSuffix "-" -}}
{{- else -}}
{{- $name := default .Chart.Name .Values.nameOverride -}}
{{- if contains $name .Release.Name -}}
{{- .Release.Name | trunc 63 | trimSuffix "-" -}}
{{- else -}}
{{- printf "%s-%s" .Release.Name $name | trunc 63 | trimSuffix "-" -}}
{{- end -}}
{{- end -}}
{{- end -}}

{{- define "agileplanner.chart" -}}
{{- printf "%s-%s" .Chart.Name .Chart.Version | replace "+" "_" | trunc 63 | trimSuffix "-" -}}
{{- end -}}

{{/* Labels on every object. */}}
{{- define "agileplanner.labels" -}}
helm.sh/chart: {{ include "agileplanner.chart" . }}
{{ include "agileplanner.selectorLabels" . }}
{{- if .Chart.AppVersion }}
app.kubernetes.io/version: {{ .Chart.AppVersion | quote }}
{{- end }}
app.kubernetes.io/managed-by: {{ .Release.Service }}
{{- end -}}

{{- define "agileplanner.selectorLabels" -}}
app.kubernetes.io/name: {{ include "agileplanner.name" . }}
app.kubernetes.io/instance: {{ .Release.Name }}
{{- end -}}

{{/* Per-component selector labels — component is passed as the second arg. */}}
{{- define "agileplanner.componentSelectorLabels" -}}
{{ include "agileplanner.selectorLabels" .root }}
app.kubernetes.io/component: {{ .component }}
{{- end -}}

{{- define "agileplanner.serviceAccountName" -}}
{{- if .Values.serviceAccount.create -}}
{{- default (include "agileplanner.fullname" .) .Values.serviceAccount.name -}}
{{- else -}}
{{- default "default" .Values.serviceAccount.name -}}
{{- end -}}
{{- end -}}

{{/*
Fully-qualified image reference. Call with a dict: {root, repository, tag}.
Registry is optional so local/daemon-loaded images work unprefixed.
*/}}
{{- define "agileplanner.image" -}}
{{- $registry := .root.Values.image.registry -}}
{{- $tag := default .root.Chart.AppVersion .tag -}}
{{- if $registry -}}
{{- printf "%s/%s:%s" (trimSuffix "/" $registry) .repository $tag -}}
{{- else -}}
{{- printf "%s:%s" .repository $tag -}}
{{- end -}}
{{- end -}}

{{- define "agileplanner.api.fullname" -}}
{{- printf "%s-api" (include "agileplanner.fullname" .) | trunc 63 | trimSuffix "-" -}}
{{- end -}}

{{- define "agileplanner.web.fullname" -}}
{{- printf "%s-web" (include "agileplanner.fullname" .) | trunc 63 | trimSuffix "-" -}}
{{- end -}}

{{/* Secret holding the DB connection string — the chart's own, or a pre-existing one. */}}
{{- define "agileplanner.database.secretName" -}}
{{- if .Values.database.existingSecret -}}
{{- .Values.database.existingSecret -}}
{{- else -}}
{{- printf "%s-db" (include "agileplanner.fullname" .) | trunc 63 | trimSuffix "-" -}}
{{- end -}}
{{- end -}}

{{- define "agileplanner.database.secretKey" -}}
{{- if .Values.database.existingSecret -}}
{{- .Values.database.existingSecretKey -}}
{{- else -}}
connection-string
{{- end -}}
{{- end -}}

{{- define "agileplanner.postgres.fullname" -}}
{{- printf "%s-postgres" (include "agileplanner.fullname" .) | trunc 63 | trimSuffix "-" -}}
{{- end -}}

{{- define "agileplanner.keycloak.fullname" -}}
{{- printf "%s-keycloak" (include "agileplanner.fullname" .) | trunc 63 | trimSuffix "-" -}}
{{- end -}}

{{- define "agileplanner.keycloak.adminSecretName" -}}
{{- printf "%s-keycloak-admin" (include "agileplanner.fullname" .) | trunc 63 | trimSuffix "-" -}}
{{- end -}}

{{/*
Keycloak URL the API resolves OIDC metadata through. An explicit internalUrl wins; otherwise
the bundled Keycloak's in-cluster Service, else the public URL.
*/}}
{{- define "agileplanner.keycloak.internalUrl" -}}
{{- if .Values.keycloak.internalUrl -}}
{{- .Values.keycloak.internalUrl -}}
{{- else if .Values.keycloak.deploy -}}
{{- printf "http://%s:%v" (include "agileplanner.keycloak.fullname" .) .Values.keycloak.service.port -}}
{{- else -}}
{{- .Values.keycloak.url -}}
{{- end -}}
{{- end -}}

{{/*
Resolve a password that must stay stable across upgrades. Call with a dict:
  {root, value, secretName, secretKey}
Order: the provided value, else the key already stored in the named Secret (kept via a
cluster lookup so a generated password survives `helm upgrade`), else a fresh random string.
Returns "" during `helm template`/lint (no cluster to look up), which is fine — nothing is
applied then. Each caller should invoke this ONCE per render and reuse the result, since a
fresh call yields a fresh random value.
*/}}
{{- define "agileplanner.stablePassword" -}}
{{- if .value -}}
{{- .value -}}
{{- else -}}
{{- $existing := lookup "v1" "Secret" .root.Release.Namespace .secretName -}}
{{- if and $existing $existing.data (index $existing.data .secretKey) -}}
{{- index $existing.data .secretKey | b64dec -}}
{{- else -}}
{{- randAlphaNum 24 -}}
{{- end -}}
{{- end -}}
{{- end -}}

{{/*
Aspire service-discovery endpoint name. AddKeycloakJwtBearer(serviceName: "keycloak")
resolves through Microsoft.Extensions.ServiceDiscovery, which reads
Services__keycloak__<scheme>__0 from configuration — so the key must match the URL's scheme.
*/}}
{{- define "agileplanner.keycloak.scheme" -}}
{{- if hasPrefix "https://" (include "agileplanner.keycloak.internalUrl" .) -}}
https
{{- else -}}
http
{{- end -}}
{{- end -}}

{{/* Shared env for the API and the migration Job. */}}
{{- define "agileplanner.database.env" -}}
- name: ConnectionStrings__postgresdb
  valueFrom:
    secretKeyRef:
      name: {{ include "agileplanner.database.secretName" . }}
      key: {{ include "agileplanner.database.secretKey" . }}
{{- end -}}
