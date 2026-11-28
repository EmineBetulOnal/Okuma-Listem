# Seed imajı (#5): Kubernetes'te seed Job'ı bu imajı çalıştırır. Derleme bağlamı db/seed/:
#   docker build -t okuma-listem-seed db/seed
# Bağlantı PG* ortam değişkenlerinden okunur (PGHOST, PGDATABASE, PGUSER, PGPASSWORD).
FROM postgres:16-alpine
COPY seed.sql /seed/seed.sql
USER postgres
CMD ["psql", "-v", "ON_ERROR_STOP=1", "-f", "/seed/seed.sql"]
