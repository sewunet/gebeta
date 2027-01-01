---
title: Settings
---
# Settings

For the administrator: the companies, departments and cost centres, how documents are numbered, public holidays, alerts, and who may sign in and do what.

{{screens}}

## Companies

**Companies** holds each company of the group: its name in English and Amharic, TIN, VAT registration, whether it withholds tax, its fiscal year and its address. Most settings of the modules are kept per company.

## Departments and cost centres

- **Departments**: each with its name in English and Amharic, a manager and a deputy. Letters sent to a department reach both.
- **Cost centres**: the parts of the company whose figures are followed apart: head office, a factory, an estate, a branch.

## Numbering

**Naming series** sets how each kind of document is numbered, for example `SINV-.FY.-.#####` gives `SINV-2019-00001`. `.FY.` is the fiscal year and `.#####` the running number. A number is never given twice.

## Public holidays

**Public holidays** lists the Ethiopian public holidays and the company's own days off. Leave and attendance do not count them as working days.

## Alerts

An **alert** tells the people of a role when something needs attention: invoices overdue, loans ending, contracts expiring. They see it under the bell.

## Users and roles

1. **Roles**: a role is a set of rights. For each kind of record there is a right for each action: read, create, edit, submit, cancel, approve. Copy a role to make a similar one.
2. **Users**: each person who signs in, with their roles and the companies they may work in.

People see only the screens and actions their roles allow, and only the companies they are given. Nobody can give themselves more rights than they have by managing users and roles. Every change to a record is kept in its history.

## Step by step: a role for store clerks

These pictures were taken while doing the task in the demo company, Abay Food Complex. The part to click, or the part that changed, is outlined in gold.

1. In **Settings › Roles**, choose **New role**.

   ![The list of roles](../img/en/settings-1.jpg)

2. Type the name and what the role does.

   ![The new role form](../img/en/settings-2.jpg)

3. Open a module, here **Inventory**, and tick what the role may do on each kind of record: view, create, edit, cancel and the other rights such as submit.

   ![The rights of stock entries](../img/en/settings-3.jpg)

4. Choose **Save**. Give the role to users from **Settings › Users**.

   ![The saved role](../img/en/settings-4.jpg)
