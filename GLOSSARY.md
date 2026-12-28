# Glossary

The words this project uses for its load tests and its monitoring.

**Dropped request**:
A request a **Load test** should have sent but couldn't start on time. It never reached an API.
_Avoid_: failed request

**Failed request**:
A request a **Load test** sent that got an error or no answer.
_Avoid_: dropped request

**Hardware limit**:
The most CPU and memory one API or database server may use.
_Avoid_: cap

**Load generator**:
The program that sends the requests of a **Load test**.

**Load test**:
One run that sends requests to the APIs at a **Target rate** for a set time.
_Avoid_: stress test, benchmark

**Load-test mode**:
The state in which the APIs accept any number of requests and run within a **Hardware limit**, so that a **Load test** gives useful results.

**Monitoring**:
The programs that collect and show what this project's services do, seen in Kibana.
_Avoid_: observability stack

**Reached rate**:
The requests per second a **Load test** actually achieved.
_Avoid_: rate

**Request details**:
What is recorded about one single request: its log lines, its steps, and its database queries.
_Avoid_: telemetry, traces

**Response time**:
How long a request takes to be answered. A **Load test** result measures it in the **Load generator**. Kibana shows it as measured in the API, so without the time on the way there.
_Avoid_: latency

**Target rate**:
The requests per second the admin asked a **Load test** to send.
_Avoid_: rate
