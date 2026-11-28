{{/* Ortak etiketler */}}
{{- define "ol.etiketler" -}}
app.kubernetes.io/part-of: okuma-listem
app.kubernetes.io/instance: {{ .Release.Name }}
app.kubernetes.io/managed-by: {{ .Release.Service }}
helm.sh/chart: {{ .Chart.Name }}-{{ .Chart.Version }}
{{- end }}

{{/* Seçici etiketleri: (dict "kok" $ "ad" "identity") */}}
{{- define "ol.secici" -}}
app.kubernetes.io/name: {{ .ad }}
app.kubernetes.io/instance: {{ .kok.Release.Name }}
{{- end }}

{{/* Tam imaj adı: (dict "kok" $ "ad" "identity") */}}
{{- define "ol.imaj" -}}
{{- $i := .kok.Values.imaj -}}
{{- if $i.kayitDefteri -}}{{ $i.kayitDefteri }}/{{- end -}}{{ $i.onEk }}{{ .ad }}:{{ $i.etiket }}
{{- end }}

{{- define "ol.gizliAdi" -}}
{{- .Values.global.gizliAdi -}}
{{- end }}

{{/*
.NET bileşenlerinin ortak ortam değişkenleri. Bağlantı dizeleri, parolalar Secret'tan
okunarak Kubernetes'in $(DEGISKEN) genişletmesiyle kurulur; parola hiçbir ConfigMap'e yazılmaz.
*/}}
{{- define "ol.dotnetOrtam" -}}
- name: ASPNETCORE_ENVIRONMENT
  value: {{ .Values.ortam | quote }}
- name: Logging__LogLevel__Default
  value: {{ .Values.logSeviyesi | quote }}
- name: OKUMA_DB_SIFRE
  valueFrom: { secretKeyRef: { name: {{ include "ol.gizliAdi" . }}, key: veritabani-sifre } }
- name: OKUMA_MQ_SIFRE
  valueFrom: { secretKeyRef: { name: {{ include "ol.gizliAdi" . }}, key: rabbitmq-sifre } }
- name: ConnectionStrings__OkumaListem
  value: {{ include "ol.dbBaglanti" . | quote }}
- name: ConnectionStrings__RabbitMq
  value: "amqp://{{ .Values.global.rabbitmq.kullanici }}:$(OKUMA_MQ_SIFRE)@{{ .Values.rabbitmq.host }}:{{ .Values.rabbitmq.port }}"
- name: Jwt__Anahtar
  valueFrom: { secretKeyRef: { name: {{ include "ol.gizliAdi" . }}, key: jwt-anahtari } }
{{- end }}

{{- define "ol.dbBaglanti" -}}
Host={{ .Values.veritabani.host }};Port={{ .Values.veritabani.port }};Database={{ .Values.global.veritabani.ad }};Username={{ .Values.global.veritabani.kullanici }};Password=$(OKUMA_DB_SIFRE);Gss Encryption Mode=Disable
{{- end }}

{{/* Kullanıcının verdiği ek ortam değişkenleri (map → liste). */}}
{{- define "ol.ekOrtam" -}}
{{- range $ad, $deger := . }}
- name: {{ $ad }}
  value: {{ $deger | toString | quote }}
{{- end }}
{{- end }}

{{/*
Servisler kendi sürümlerinin migration'ları uygulanana kadar açılmaz:
migrator imajı "--bekle" ile çalışır, eksik betik kalmayınca çıkar.
*/}}
{{- define "ol.migrationBekle" -}}
- name: migration-bekle
  image: {{ include "ol.imaj" (dict "kok" . "ad" "migrator") }}
  imagePullPolicy: {{ .Values.imaj.cekmePolitikasi }}
  args: ["--bekle"]
  env:
    - name: OKUMA_DB_SIFRE
      valueFrom: { secretKeyRef: { name: {{ include "ol.gizliAdi" . }}, key: veritabani-sifre } }
    - name: ConnectionStrings__OkumaListem
      value: {{ include "ol.dbBaglanti" . | quote }}
  resources:
    requests: { cpu: 10m, memory: 64Mi }
    limits: { memory: 192Mi }
  securityContext:
    {{- include "ol.guvenlik" . | nindent 4 }}
{{- end }}

{{/* .NET imajları "app" (uid 1654) kullanıcısıyla çalışır. Kullanıcı adı imajda isimle tanımlı
     olduğu için runAsNonRoot'un denetleyebilmesi adına uid açıkça verilir. */}}
{{- define "ol.guvenlik" -}}
runAsNonRoot: true
runAsUser: 1654
runAsGroup: 1654
allowPrivilegeEscalation: false
capabilities: { drop: [ALL] }
{{- end }}

{{- define "ol.cekmeGizlileri" -}}
{{- with .Values.imaj.cekmeGizlileri }}
imagePullSecrets:
  {{- toYaml . | nindent 2 }}
{{- end }}
{{- end }}
