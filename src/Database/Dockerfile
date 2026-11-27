# syntax=docker/dockerfile:1
# Liquibase with the SQL Server JDBC driver and the SupaDupa changelogs. Build from this folder:
#   docker build -t supadupa/db-migrations src/Database
# Run (creates missing databases, then applies every changelog; see update.sh for settings):
#   docker run --rm -e DB_HOST=host.docker.internal -e DB_PASSWORD=... supadupa/db-migrations

FROM liquibase/liquibase:5.0.3

# Liquibase 5 no longer bundles JDBC drivers.
ARG MSSQL_JDBC_VERSION=13.2.1.jre11
ADD --chmod=644 https://repo1.maven.org/maven2/com/microsoft/sqlserver/mssql-jdbc/${MSSQL_JDBC_VERSION}/mssql-jdbc-${MSSQL_JDBC_VERSION}.jar /liquibase/lib/

COPY --chown=liquibase:liquibase . /liquibase/changelog/

ENTRYPOINT ["bash", "/liquibase/changelog/update.sh"]
