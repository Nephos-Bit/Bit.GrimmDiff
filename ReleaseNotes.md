# GrimmDiff 0.1.15

## Deutsch

### Neuerungen übersichtlich erklärt

Nach einem Update zeigt GrimmDiff jede Änderung mit einer kurzen Überschrift und einer ausführlicheren Erläuterung an.

### Repository-Dashboard für Architektur und Datenflüsse

Das neue Dashboard zeigt von der KI nach ihrer Aufgabe benannte Module mit dem jeweiligen Bereich darunter und ihren übergeordneten Datenflüssen. Komplexe Module lassen sich über benannte Untergruppen Ebene für Ebene bis zu den Komponenten öffnen. Testdateien und Testprojekte werden vor der Analyse ausgeschlossen, damit sie die Architektur nicht verfälschen; ältere gespeicherte Dashboard-Stände benötigen deshalb einen neuen Scan. Datenflüsse werden mit Quelle und Ziel, Beziehung und Beleg dargestellt; mögliche Datenlecks und statische Performance-Verdachtsstellen stehen in eigenen Listen mit kurzen Beschreibungen. Belegte Quellen und Ziele der Verdachtsstellen führen per Modul-Link direkt zum passenden Knoten im Strukturgraphen. Architekturvorschläge und nicht abgedeckte Dateien bleiben sichtbar.

### Ruhigere Listen im Dashboard

Die Datenflussliste startet eingeklappt und lässt sich bei Bedarf mit ihren Details öffnen. Datenflüsse erscheinen als klare Zeilen mit Überschrift und Beschreibung. Datenlecks und Performance-Verdachtsfälle lassen sich wie Empfehlungen direkt am jeweiligen Eintrag aufklappen. Das Seitenfenster scrollt gemeinsam, ohne zusätzliche Scrollleisten innerhalb der Listen.

### Datenflussgerechte Modulanordnung und Empfehlungen am Eintrag

Das Dashboard ordnet verbundene Module und die Komponenten innerhalb eines Moduls in Flussrichtung an. Ihre Pfeile sind schon vor der Auswahl sichtbar; Module ohne belegte Verbindung stehen getrennt. Große Detailgraphen werden in begrenzten Gruppen und Spalten dargestellt. Anklickbare Breadcrumbs führen direkt zu übergeordneten Ebenen zurück. Die Modulübersicht passt den Startzoom so an, dass alle Module zu sehen sind. Über zwei gleichwertige Schaltflächen in der linken vertikalen Werkzeugleiste wechselt man zwischen Dashboard und Diff; die Diff-Ansicht bleibt voreingestellt. Die Werkzeugleisten-Icons werden bei Hover und für die gewählte Ansicht ohne dunkle Hoverfläche grün markiert. Beide Ansichten sind unter der Kopfzeile durch dieselbe Trennlinie abgegrenzt.

### Dashboard-Stand bleibt nach einem Neustart erhalten

GrimmDiff speichert abgeschlossene Dashboard-Analysen je Repository außerhalb des Repository-Ordners. Beim erneuten Öffnen wird der Stand geladen und anhand des aktuellen Dateistands als aktuell oder veraltet gekennzeichnet.

### Eigene KI-Freigabe für Quelltextanalysen

Der Dashboard-Scan startet nur manuell und benötigt eine eigene, widerrufbare Repository-Freigabe. Geschützte, binäre und zu große Dateien werden ausgeschlossen; nach Änderungen kennzeichnet GrimmDiff das Ergebnis als veraltet.

## English

### What's new at a glance

After an update, GrimmDiff shows each change with a short heading and a more detailed explanation.

### Repository dashboard for architecture and data flows

The new dashboard shows modules named by AI for their function, with each area shown underneath, and their high-level data flows. Complex modules can be opened through named subgroups, one level at a time, down to individual components. Test files and test projects are excluded before analysis so they cannot distort the architecture; older saved dashboard results therefore require a new scan. Flows show source and target, relation, and evidence; possible data leaks and static performance suspicions have their own lists with short descriptions. Evidenced sources and targets of suspicions link directly to the corresponding module in the structure graph. Architecture suggestions and files outside the analysis remain visible.

### Cleaner dashboard lists

The data flow list starts collapsed and can be opened with its details when needed. Data flows appear as clear rows with a heading and description. Possible data leaks and performance suspicions expand at their own entries, just like recommendations. The information pane scrolls as one area, without extra scrollbars inside the lists.

### Flow-based module layout and inline recommendations

The dashboard places connected modules and components within a module in data-flow order. Their arrows appear before selection, while modules without an evidenced connection appear separately. Large detail graphs use bounded groups and columns. Clickable breadcrumbs jump directly to parent levels. The initial module zoom fits every module in the overview. Two equal buttons in the left vertical toolbar switch between dashboard and diff, with diff selected by default. Toolbar icons turn green on hover and for the selected view without a dark hover background. Both views use the same divider below the header.

### Dashboard results survive a restart

GrimmDiff saves completed dashboard analyses per repository outside the repository folder. Reopening a repository loads its saved result and marks it current or stale based on the present file snapshot.

### Separate AI approval for source analysis

Dashboard scans start only on request and require separate, revocable repository approval. Protected, binary, and oversized files are excluded; GrimmDiff marks results stale after changes.
