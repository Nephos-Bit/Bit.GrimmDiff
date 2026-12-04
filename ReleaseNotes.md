# GrimmDiff 0.1.15

## Deutsch

### Neuerungen übersichtlich erklärt

Nach einem Update zeigt GrimmDiff jede Änderung mit einer kurzen Überschrift und einer ausführlicheren Erläuterung an.

### Projektkarte für den Einstieg ins Repository

Die Projektkarte zeigt Module, Ordner und Dateien sofort und ohne KI-Analyse, einschließlich Tests und ausgeschlossener Dateien. Eine schmale Suche, ein kompakter Dateibaum und in Hell- und Dunkelmodus sichtbare Iconaktionen erleichtern die Navigation. Nach einem manuellen Scan ergänzt sie Aufgabenbeschreibungen, erkannte Komponenten und deren Beziehungen. Analyseumfang, ausgeschlossene Dateien und ein veralteter Stand bleiben sichtbar.

### Beziehungen gezielt verfolgen

Zu einer ausgewählten Komponente erscheinen eingehende und ausgehende Beziehungen sowie ein aufklappbarer, statisch erkannter Verarbeitungspfad mit Belegen. Fehlende Beziehungen werden nicht als Beweis für fehlende Verbindungen dargestellt. Der bisherige Strukturgraph bleibt zusätzlich verfügbar und fokussiert bei einer Auswahl die Komponente und ihre direkten Nachbarn.

### Änderungen und Belege direkt prüfen

Die Projektkarte markiert die Dateien des gewählten Commits oder die aktuellen Änderungen; die Struktur bleibt als aktueller Dateistand gekennzeichnet. Belege öffnen schreibgeschützt an der betreffenden Zeile innerhalb der App, und geänderte Textdateien lassen sich im Diff anzeigen. Befunde erscheinen an betroffenen Komponenten und bleiben zusätzlich gesammelt zugänglich.

### Dashboard-Stand bleibt nach einem Neustart erhalten

GrimmDiff speichert abgeschlossene Dashboard-Analysen je Repository außerhalb des Repository-Ordners. Beim erneuten Öffnen wird der Stand geladen und anhand des aktuellen Dateistands als aktuell oder veraltet gekennzeichnet.

### Eigene KI-Freigabe für Quelltextanalysen

Der Dashboard-Scan startet nur manuell und benötigt eine eigene, widerrufbare Repository-Freigabe. Geschützte, binäre und zu große Dateien werden ausgeschlossen; nach Änderungen kennzeichnet GrimmDiff das Ergebnis als veraltet.

## English

### What's new at a glance

After an update, GrimmDiff shows each change with a short heading and a more detailed explanation.

### Project map for exploring a repository

The project map shows modules, folders and files immediately without an AI scan, including tests and excluded files. A narrow search field, a compact file tree and icon actions visible in light and dark themes make navigation easier. A manual scan adds purpose summaries, identified components and their relations. Analysis coverage, excluded files and stale results remain visible.

### Follow relevant relations

Selecting a component shows incoming and outgoing relations and an expandable, statically identified processing path with evidence. Missing relations are not presented as proof that no connection exists. The existing structure graph remains available and focuses a selected component and its direct neighbors.

### Check changes and evidence directly

The project map highlights files from the selected commit or current changes while labeling the structure as the current file state. Evidence opens read-only at the relevant line inside the app, and changed text files can be opened in the diff. Findings appear beside affected components and remain available as a complete list.

### Dashboard results survive a restart

GrimmDiff saves completed dashboard analyses per repository outside the repository folder. Reopening a repository loads its saved result and marks it current or stale based on the present file snapshot.

### Separate AI approval for source analysis

Dashboard scans start only on request and require separate, revocable repository approval. Protected, binary, and oversized files are excluded; GrimmDiff marks results stale after changes.
