#!/usr/bin/env python3
"""Writes the two TC-80 fixtures, tc80-teachers.csv and tc80-curricula.csv, from a fixed seed.

Together the files hold 200 data rows, 7 of them invalid:
  * teachers (100 rows): three e-mail addresses without an at sign (data rows 17, 58 and 91);
  * curricula (100 rows): a negative lab-hours cell (row 12), a negative seminar-hours cell (row 47) and the second
    occurrence of two course codes (rows 70 and 85).
Names are invented and every address is on ura.example. The files reference the faculty F1 and the programme TC80, which the
test creates. Run from this directory; the output is committed, so the tests never depend on this script.
"""

import random

SEED = 80
FIRST = ["Andrei", "Bianca", "Cezar", "Daria", "Emil", "Florina", "Gabriel", "Irina", "Lucian", "Maria", "Nicolae", "Oana", "Paul", "Raluca", "Sorin", "Teodora", "Victor", "Zoe"]
LAST = ["Aldea", "Barbu", "Costin", "Dragomir", "Enache", "Fotescu", "Georgescu", "Hanganu", "Ilie", "Jitaru", "Lazar", "Manolache", "Neagu", "Olaru", "Preda", "Radu", "Stanciu", "Toma"]
TITLES = ["Prof. dr.", "Conf. dr.", "Lect. dr.", "Asist. dr."]
EMPLOYMENT = ["tenured", "associate", "external"]
TOPICS = ["Algoritmi", "Baze de date", "Rețele", "Statistică", "Economie", "Contabilitate", "Drept comercial", "Marketing", "Management", "Informatică economică"]

BROKEN_TEACHER_ROWS = {17: "adresa-fara-arond", 58: "nume.prenume.ura.example", 91: "@ura.example"}


def teachers(rng):
    lines = ["full_name;academic_title;email;primary_faculty;department;employment;affiliation"]
    for row in range(1, 101):
        first, last = rng.choice(FIRST), rng.choice(LAST)
        email = BROKEN_TEACHER_ROWS.get(row, f"{first}.{last}.{row:03d}@ura.example".lower())
        lines.append(f"{first} {last};{rng.choice(TITLES)};{email};F1;;{rng.choice(EMPLOYMENT)};")
    return lines


def curricula(rng):
    lines = ["program;course_code;name;name_en;study_year;semester;hours_lecture;hours_seminar;hours_lab;hours_project;ects;optional;department"]
    codes = {}
    for row in range(1, 101):
        code = f"C{row:03d}"
        if row == 70:
            code = "C020"
        if row == 85:
            code = "C045"
        lab, seminar = rng.choice([0, 1, 2]), rng.choice([1, 2])
        if row == 12:
            lab = -1
        if row == 47:
            seminar = -2
        year, semester = rng.choice([1, 2, 3]), rng.choice([1, 2])
        name = f"{rng.choice(TOPICS)} {row}"
        lines.append(f"TC80;{code};{name};;{year};{semester};{rng.choice([1, 2, 3])};{seminar};{lab};0;{rng.choice([4, 5, 6])};nu;")
        codes[code] = codes.get(code, 0) + 1
    return lines


def write(name, lines):
    with open(name, "w", encoding="utf-8", newline="\n") as handle:
        handle.write("\n".join(lines) + "\n")


if __name__ == "__main__":
    write("tc80-teachers.csv", teachers(random.Random(SEED)))
    write("tc80-curricula.csv", curricula(random.Random(SEED + 1)))
