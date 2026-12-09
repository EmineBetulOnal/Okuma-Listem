# Okuma Listem

**English** · [Türkçe](README.tr.md)

[![CI](https://github.com/EmineBetulOnal/Okuma-Listem/actions/workflows/ci.yml/badge.svg)](https://github.com/EmineBetulOnal/Okuma-Listem/actions/workflows/ci.yml)
![.NET 10](https://img.shields.io/badge/.NET-10-512BD4?logo=dotnet&logoColor=white)
![PostgreSQL 16](https://img.shields.io/badge/PostgreSQL-16-4169E1?logo=postgresql&logoColor=white)
![RabbitMQ](https://img.shields.io/badge/RabbitMQ-3.13-FF6600?logo=rabbitmq&logoColor=white)
![React 19](https://img.shields.io/badge/React-19-61DAFB?logo=react&logoColor=black)
![Docker](https://img.shields.io/badge/Docker-Compose-2496ED?logo=docker&logoColor=white)
![Kubernetes](https://img.shields.io/badge/Kubernetes-Helm-326CE5?logo=kubernetes&logoColor=white)

A social reading platform where readers track their books, write reviews and get **explainable, score-based recommendations** from readers with similar taste. It is built as a **.NET microservice system** with an event-driven background worker, a PostgreSQL schema designed and tuned from the ground up, and a full Docker / Kubernetes setup.

> Term project for TOBB ETÜ BİL 372 *Database Systems*. The focus is on database design (EER → relational → BCNF), constraints, triggers, transactions, indexing and query cost analysis, and on putting that database behind a realistic, production-style application.

<p align="center">
  <img src="docs/son-rapor/ekran/03-kitap-detay.png" alt="Book detail page" width="49%">
  <img src="docs/son-rapor/ekran/09-istatistik.png" alt="Admin statistics dashboard" width="49%">
</p>

## Highlights

- **Microservices behind an API gateway.** Four ASP.NET Core services (identity, catalog, reading, social) behind a YARP gateway that validates JWTs once at the edge.
- **Reliable events with a transactional outbox.** A state change and the event describing it are written in the **same database transaction**. A relay publishes them to RabbitMQ with **publisher confirms**. Nothing is lost if the broker is down.
- **At-least-once background processing.** The worker batches events, refreshes a materialized view, and **acks only after the work succeeds**. Failures go through delayed retry queues (5 s → 30 s → 2 min) and finally to a **dead-letter queue**.
- **Database design done by the book.**
  - The EER model is mapped to 17 relational tables, all in **BCNF**, with functional dependencies documented.
  - Disjoint/total specialization is enforced by a **constraint trigger**.
  - The one deliberate redundancy (a book's average rating) is kept consistent by a **trigger**. No role may update that column directly.
- **Measured, not guessed, indexing.**
  - Every index was added for a real screen and benchmarked with `EXPLAIN ANALYZE`: 3 runs, each the median of 5 timed executions.
  - Best results: **415×** faster (999 ms → 2.4 ms) for "most-liked reviews of a book", **208×** for a book's shelf counts.
  - Indexes that did *not* help are reported too.
- **Recommendations: view vs. materialized view.** A collaborative-filtering view is served from a materialized view with a covering index. Average response time drops from 1.1 ms to 0.04 ms, and the time stays flat for even the most active readers.
- **Tested against real infrastructure.**
  - 51 xUnit tests run against real PostgreSQL and RabbitMQ containers (**Testcontainers**).
  - A fault injector breaks transactions at every step to prove they **roll back completely**.
- **CI/CD and deployment.** GitHub Actions builds and tests the backend, builds the frontend and the Docker images, and lints the **Helm** chart. The same system runs with one command on Docker Compose or Kubernetes.

## Architecture

```mermaid
flowchart LR
    B[Browser] --> F["Frontend<br/>React + nginx<br/>:3000"]
    F -- /api --> G["API Gateway<br/>YARP + JWT<br/>:8080"]
    G --> I[Identity]
    G --> C[Catalog]
    G --> R[Reading]
    G --> S[Social]
    I & C & R & S --> DB[(PostgreSQL 16)]
    R & S -- outbox relay --> MQ[[RabbitMQ]]
    MQ --> W["Worker<br/>refreshes recommendations"]
    W --> DB
    M[Migrator<br/>DbUp] -. schema .-> DB
```

| Component | Responsibility |
|---|---|
| **Frontend** | React SPA served by nginx. `/api/*` is proxied to the gateway. |
| **Gateway** | Single entry point. Validates JWTs and routes `/api/{service}/*` to the right service. |
| **Identity** | Sign-up, login (BCrypt), JWT issuing, admin user management. |
| **Catalog** | Books, authors, genres, publishers; admin statistics reports. |
| **Reading** | Shelves (TBR / reading / finished / DNF), reviews and likes, reading lists, moderation, recommendations. |
| **Social** | Following, activity feed, profiles. |
| **Worker** | Consumes events and refreshes the recommendation materialized view. |
| **Migrator** | Applies versioned SQL migrations once; services start only after it succeeds. |

## Tech stack

| Area | Technologies |
|---|---|
| Backend | .NET 10, ASP.NET Core Minimal APIs, **Dapper** + Npgsql (hand-written SQL, no ORM), BCrypt, JWT |
| Gateway | YARP reverse proxy |
| Database | PostgreSQL 16: triggers, constraint triggers, views, materialized views, partial/covering indexes, roles and column-level `GRANT`s |
| Migrations | DbUp with versioned SQL scripts (`db/migrations/V###__*.sql`) |
| Messaging | RabbitMQ 3.13: topic exchange, publisher confirms, manual acks, TTL-based retry queues, DLQ |
| Frontend | React 19, TypeScript, Vite, React Router |
| Testing | xUnit v3, Testcontainers (PostgreSQL, RabbitMQ), SQL schema tests |
| DevOps | Docker Compose, Kubernetes + Helm, GitHub Actions |

## Getting started

**Requirements:** Git and [Docker Desktop](https://www.docker.com/products/docker-desktop/). To run the tests you also need the .NET 10 SDK.

```bash
git clone https://github.com/EmineBetulOnal/Okuma-Listem.git
cd Okuma-Listem

# Start the whole system (first build takes a few minutes)
docker compose -f deploy/docker-compose.yml up --build -d

# Load synthetic data: 20k books, 6k readers, 280k shelf entries (~40 s)
docker compose -f deploy/docker-compose.yml run --rm seed
```

Then open **http://localhost:3000**.

| Account | Username | Password |
|---|---|---|
| Reader (active demo user) | `okur` | `okuma123` |
| Admin | `admin` | `admin12345` |

These are local development credentials only.

| URL | What |
|---|---|
| http://localhost:3000 | Web app |
| http://localhost:8080 | API gateway |
| http://localhost:15672 | RabbitMQ management (`okuma` / `okuma`) |
| `localhost:5432` | PostgreSQL (`okuma` / `okuma`, database `okuma_listem`) |

```bash
# Run the tests (containers are started automatically)
dotnet test --solution OkumaListem.slnx

# Stop (data is kept)
docker compose -f deploy/docker-compose.yml down
```

For Kubernetes, see [docs/kubernetes.md](docs/kubernetes.md).

## Database design

- **Model:** 10 entities and 12 relationships, including disjoint/total specialization (User → Reader / Admin), a recursive M:N relationship (Follow), a weak entity (Reading Goal) and relationships with attributes (shelf status and dates, list order).
- **Schema:** 17 tables, all in BCNF, plus a recommendation view, a materialized view and two technical tables (outbox, MV status).
- **Integrity:**
  - CHECK, UNIQUE and FK constraints with deliberate `ON DELETE` rules (CASCADE / RESTRICT / SET NULL).
  - Triggers for derived data and for specialization rules.
- **Synthetic data:**
  - Generated in pure SQL (`generate_series`) in a single transaction, reproducible with `setseed`.
  - Realistic distributions: popularity skew, 60 % of picks from a reader's favourite genres, a per-book DNF tendency.

<p align="center">
  <img src="docs/son-rapor/sema.svg" alt="Relational schema" width="85%">
</p>

More detail: [EER diagram](docs/son-rapor/eer.svg) · [index analysis](db/analysis/8-indeksler.md) · [recommendation analysis](db/analysis/14-oneri.md) · [transaction scenarios](docs/transaction-senaryolari.md) · [events](docs/olaylar.md)

## Screenshots

| Recommendations | My library |
|---|---|
| ![Recommendations](docs/son-rapor/ekran/07-onerilerim.png) | ![Library](docs/son-rapor/ekran/04-kutuphanem.png) |
| **Social feed** | **Review moderation** |
| ![Social](docs/son-rapor/ekran/06-sosyal.png) | ![Moderation](docs/son-rapor/ekran/10-moderasyon.png) |

## Project structure

```
src/
  Gateway/            YARP API gateway
  Services/           Identity, Catalog, Reading, Social
  Workers/            Event consumer (recommendation refresh)
  Shared/             DB access, JWT, outbox relay, event contracts
  Tools/Migrator/     DbUp migration runner
db/
  migrations/         Versioned schema (tables, roles, triggers, views, indexes)
  seed/               Synthetic data generator
  analysis/           Index and recommendation benchmarks
frontend/             React + TypeScript SPA
deploy/               Docker Compose and Helm chart
tests/                Integration tests (Testcontainers)
docs/                 Design docs, reports (docs/raporlar/), diagrams
```

## Team

The work was split into 15 issues. Each was developed on its own branch and merged through a reviewed pull request.

| Member | Areas |
|---|---|
| **Emine Betül Önal** | Project skeleton and shared infrastructure, user tables and DB roles, identity service and gateway, social service, Kubernetes and Helm |
| **Burak Bingöl** | Catalog tables, synthetic data generator, indexes and performance analysis, catalog service, admin statistics reports |
| **Erhan Hıdır Mersin** | Reading tables and triggers, reading service, transaction scenarios and moderation, recommendation system, RabbitMQ and worker |

Full project reports (in Turkish): [midterm](docs/raporlar/ara-rapor.pdf) · [final](docs/raporlar/son-rapor.pdf)
