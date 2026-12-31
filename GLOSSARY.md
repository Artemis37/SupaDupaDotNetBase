# Glossary

The words this project uses for its platforms, its dashboard, its load tests and its monitoring.

**Account**:
One login, with the role manufacturer, agency or admin. The company behind it is described by its **Profile**.
_Avoid_: user

**Buy request**:
A purchase of vehicles by an agency, as the manufacturer sees it. The agency sees the same purchase as an **Import**.

**Dashboard**:
The area with figures across all companies. It is not a **Platform**, which belongs to one company.

**Dropped request**:
A request a **Load test** should have sent but couldn't start on time. It never reached an API.
_Avoid_: failed request

**Failed request**:
A request a **Load test** sent that got an error or no answer.
_Avoid_: dropped request

**Hardware limit**:
The most CPU and memory one API or database server may use.
_Avoid_: cap

**Import**:
A purchase of vehicles from a manufacturer, as the agency sees it. The manufacturer sees a **Buy request**.

**Lab**:
The area where the developer generates data, simulates behaviour and runs a **Load test**.

**Load generator**:
The program that sends the requests of a **Load test**.

**Load test**:
One run that sends requests to the APIs at a **Target rate** for a set time.
_Avoid_: stress test, benchmark

**Load-test mode**:
The state in which the APIs accept any number of requests and run within a **Hardware limit**, so that a **Load test** gives useful results.

**Main control**:
The part of the **Lab** that makes test data and holds the **Wipe**.

**Monitoring**:
The programs that collect and show what this project's services do, seen in Kibana.
_Avoid_: observability stack

**Order**:
An agency's attempt to sell one vehicle to a customer. It can fail, so it is not yet a sale.
_Avoid_: sale, purchase

**Platform**:
The area where a manufacturer or an agency does its daily work. There is one for each.

**Profile**:
The name and details of the company behind an **Account**.

**Reached rate**:
The requests per second a **Load test** actually achieved.
_Avoid_: rate

**Request details**:
What is recorded about one single request: its log lines, its steps, and its database queries.
_Avoid_: telemetry, traces

**Response time**:
How long a request takes to be answered. A **Load test** result measures it in the **Load generator**. Kibana shows it as measured in the API, so without the time on the way there.
_Avoid_: latency

**Sale**:
A vehicle that got a new owner for money: from a manufacturer to an agency, or from an agency to a customer. Unlike an **Order**, it can't have failed.
_Avoid_: order, purchase

**Sales value**:
The prices of a number of **Sales** added together. It says nothing about profit.
_Avoid_: revenue, earnings

**Stock**:
The vehicles a company can sell now.
_Avoid_: inventory

**Target rate**:
The requests per second the admin asked a **Load test** to send.
_Avoid_: rate

**Wipe**:
Deleting all data of all services at once, so that work starts from nothing. The results of a **Load test** and the **Monitoring** data stay.
_Avoid_: reset, clear
