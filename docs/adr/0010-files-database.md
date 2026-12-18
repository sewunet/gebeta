# ADR 0010: Attachments in a database of their own

- Status: Accepted
- Date: 2026-12-18

## Context

Attachments (step 61) kept their bytes in the main database. With the Documentation Office every letter is scanned, so files will soon
outweigh all other data and make each backup, restore and copy of the main database slow.

## Decision

- The **bytes** of every module's attachments live in a second PostgreSQL database, schema `files`, with its own migrations
  (`FilesDbContext`). The **description** (name, type, size, SHA-256, the record it belongs to) stays in `core.attachment`, with the
  permission checks and the record's history.
- `ConnectionStrings:Files` names it. Without it, Gebeta uses the main database's server and user and adds `_files` to its name:
  `gebeta` → `gebeta_files`. `--migrate` creates it when it is missing.
- Modules never open this database; they go through Core's attachments.

## Consequences

- Two databases cannot commit together. The bytes are saved **before** the record that names them and deleted **after** it. A failure in
  between leaves at worst bytes nobody names, which cost only space. Nothing deletes such bytes by itself: with the main database restored
  from an older backup, or the wrong one connected, an automatic clean-up would delete good files.
- Both databases are backed up and restored **together**. A file listed but missing is reported as such when it is opened.
- `/health/ready` checks both.

## Upgrading an older installation

`--migrate` moves the files: each is copied, read back and compared by SHA-256, and only then removed from the main database. An interrupted
move continues at the next run. The migration that drops the old table refuses to run while a file is left in it.
