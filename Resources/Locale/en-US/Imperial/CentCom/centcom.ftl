## Commands

cmd-centcomannounce-desc = Sends a templated Central Command announcement with the station number.
cmd-centcomannounce-help = Usage: {$command} <template> [color] [station-code-pattern]
    Optional arguments can be omitted or replaced with "-" to use the default value.
cmd-centcomannounce-hint-template = announcement template
cmd-centcomannounce-hint-color = announcement color, default {$default}
cmd-centcomannounce-error-template = Announcement template "{$template}" not found.
cmd-centcomannounce-error-no-station = There are no stations on the map.

cmd-centcom-hint-station-code = regular expression for the station number in its name, default {$default}
cmd-centcom-error-color = Could not parse color "{$color}".
cmd-centcom-error-station-code = Invalid station number regular expression: "{$pattern}".

cmd-centcomsendpaper-desc = Sends a templated Central Command document to a fax: station number, date, CentCom operator and captain are filled in automatically.
cmd-centcomsendpaper-help = Usage: {$command} <template> <fax> [operator] [decision] [stamp] [stamp-color] [year-offset] [utc-offset] [captain-job] [first-names] [surnames] [station-code-pattern]
    Optional arguments can be omitted or replaced with "-" to use the default value.
    Put a multi-word decision in quotes; it is required for templates that need one.
cmd-centcomsendpaper-hint-template = document template
cmd-centcomsendpaper-hint-fax = fax name (or part of it)
cmd-centcomsendpaper-hint-operator = CentCom operator name, or "-" to keep the previous one (or make one up)
cmd-centcomsendpaper-hint-decision = decision text in quotes, or "-"
cmd-centcomsendpaper-hint-stamp-state = stamp sprite state, default {$default}
cmd-centcomsendpaper-hint-stamp-color = stamp signature color, default {$default}
cmd-centcomsendpaper-hint-year-offset = year offset from the real one, default {$default}
cmd-centcomsendpaper-hint-utc-offset = date time zone in hours from UTC, default {$default}
cmd-centcomsendpaper-hint-captain-job = job whose holder is named as the captain, default {$default}
cmd-centcomsendpaper-hint-first-names = CentCom operator first name dataset, default {$default}
cmd-centcomsendpaper-hint-surnames = CentCom operator surname dataset, default {$default}
cmd-centcomsendpaper-error-template = Document template "{$template}" not found.
cmd-centcomsendpaper-error-fax-not-found = No fax named "{$query}" found.
cmd-centcomsendpaper-error-multiple-faxes = Several faxes match "{$query}", be more specific.
cmd-centcomsendpaper-error-no-station = Fax "{$query}" does not belong to any station.
cmd-centcomsendpaper-error-decision = This template requires decision text.
cmd-centcomsendpaper-error-number = Could not parse number "{$value}".
cmd-centcomsendpaper-error-prototype = Prototype "{$id}" not found or empty.

## Signatures

centcom-acting-captain = Acting Station Captain
centcom-operator-name = {$name} {$surname}

centcom-operator-first-name-1 = James
centcom-operator-first-name-2 = John
centcom-operator-first-name-3 = Robert
centcom-operator-first-name-4 = Michael
centcom-operator-first-name-5 = William
centcom-operator-first-name-6 = David
centcom-operator-first-name-7 = Richard
centcom-operator-first-name-8 = Thomas
centcom-operator-first-name-9 = Daniel
centcom-operator-first-name-10 = Edward

centcom-operator-surname-1 = Smith
centcom-operator-surname-2 = Johnson
centcom-operator-surname-3 = Williams
centcom-operator-surname-4 = Brown
centcom-operator-surname-5 = Miller
centcom-operator-surname-6 = Davis
centcom-operator-surname-7 = Wilson
centcom-operator-surname-8 = Moore
centcom-operator-surname-9 = Taylor
centcom-operator-surname-10 = Clark

## Announcement and document templates

centcom-announce-greeting-desc = Central Command operators assigned to the shift
centcom-announce-greeting = Station { $station }, this is Central Command. Central Command operators have been assigned to duty for this shift. We expect prompt completion of the station objective and your feedback. Glory to NT!
centcom-announce-goal-request-desc = Station objective status request
centcom-announce-goal-request = Station { $station }, this is Central Command. A station objective status request has been sent. A reply is expected within 15 minutes. Glory to NT!
centcom-announce-report-received-desc = Objective report received
centcom-announce-report-received = Station { $station }, this is Central Command. Attention, station Command. The objective report has been received. Expect further instructions within 10 minutes. Glory to NT!
centcom-announce-report-not-received-desc = Objective report not received — Heads' pay cut
centcom-announce-report-not-received = Station { $station }, this is Central Command. 15 minutes have passed and we have still not received the objective report. As a result, the Heads of Staff will have their pay cut. Glory to NT!
centcom-announce-report-invalid-form-desc = Report filled out incorrectly
centcom-announce-report-invalid-form = Station { $station }, this is Central Command. We have received a report that is not legally valid. Reminder: any report not following the form is disposed of automatically and is not reviewed. You are ordered to send the requested legally valid report immediately.
centcom-announce-goal-completed-desc = Objective completed, crew transfer order issued
centcom-announce-goal-completed = Station { $station }, this is Central Command. Attention, station Command. The objective completion report has been received. The crew transfer order has been drawn up, filed and sent to your fax. Excellent work, glory to NT!
centcom-announce-goal-still-achievable-desc = Objective can still be completed
centcom-announce-goal-still-achievable = Station { $station }, this is Central Command. Having analysed your reports, we have concluded that the shift objective can still be completed! We expect it to be fully completed as soon as possible, along with a report in the form approved by NanoTrasen standards. Glory to NT!
centcom-announce-goal-failed-desc = Shift objective failed, evacuation approved
centcom-announce-goal-failed = Station { $station }, this is Central Command. We have received your report. Given the situation on the station, the shift objective is considered failed! Evacuation protocols are approved and shift pay is cancelled. Glory to NT!
centcom-announce-instructions-faxed-desc = Instructions sent to the fax
centcom-announce-instructions-faxed = Station { $station }, this is Central Command. Instructions have been sent to your fax so we can get the full picture of whether the objective can be completed. Glory to NT!
centcom-announce-acting-captain-request-desc = Acting Captain appointment request
centcom-announce-acting-captain-request = Station { $station }, this is Central Command. Due to the station being understaffed from the start, further instructions on appointing an Acting Captain have been sent to you. We expect a reply within 20 minutes. Glory to NT!
centcom-announce-acting-captain-assigned-desc = Acting Captain appointed
centcom-announce-acting-captain-assigned = Station { $station }, this is Central Command. We have received the Acting Captain appointment report. Congratulations to the new Acting Captain! We hope for productive cooperation. Glory to NT!
centcom-announce-acting-captain-not-assigned-desc = Acting Captain not appointed — pay cut threatened
centcom-announce-acting-captain-not-assigned = Station { $station }, this is Central Command. We have still not received the Acting Captain appointment report. If the situation does not change within 10 minutes, the pay of all station employees will be cut by 15%. Get organized immediately. Glory to NT!
centcom-announce-report-still-pending-desc = One of the requested reports was not received
centcom-announce-report-still-pending = Station { $station }, this is Central Command. We have still not received one of the requested reports. We expect it within 5 minutes. Glory to NT!
centcom-announce-unauthorized-shuttle-desc = Shuttle called without authorization
centcom-announce-unauthorized-shuttle = Station { $station }, this is Central Command. We have registered an attempt to call the evacuation shuttle without the required authorization or supporting documents. Station Command is ordered to report the situation to our fax immediately. Glory to NT!

centcom-paper-goal-report-request-name = Order to submit an objective completion report
centcom-paper-goal-report-request =
    {"["}head=1]╔══════════════════╗{"["}/head]
    {"["}color=#1D651D]{"["}head=6]                ░░███░█████░█████░░░░░░{"["}/color]{"["}/head]
    {"["}color=#1D651D]{"["}head=6]                ░░██░░██░░░░██░░░░░░░░░{"["}/color]{"["}/head]
    {"["}color=#1D651D]{"["}head=6]                ░░█░░░██░░░░██░░░░░░█░░{"["}/color]{"["}/head]
    {"["}color=#1D651D]{"["}head=6]                ░░░░░░██░░░░██░░░░░██░░{"["}/color]{"["}/head]
    {"["}color=#1D651D]{"["}head=6]                ░░░░░░█████░█████░███░░{"["}/color]{"["}/head]

    {"["}head=1]╚══════════════════╝{"["}/head]
    {"["}head=2]╔══════════════════════════╗{"["}/head]
    {"["}head=2]   ORDER TO SUBMIT AN{"["}/head]
    {"["}head=2]   OBJECTIVE COMPLETION REPORT{"["}/head]
    {"["}head=2]   ══════════════════════════ {"["}/head]
    {"["}head=2]{"["}/head]{"["}bold]    FORM:{"["}/bold] NT-CC-CMD-DCR
    {"["}head=2]{"["}/head]{"["}bold]    STATION:{"["}/bold] NT14-{ $station }
    {"["}head=2]{"["}/head]{"["}bold]    DATE:{"["}/bold] { $date }.
    {"["}head=2]{"["}/head]    ACCOUNTABLE PERSON: { $operator }
    {"["}head=2]{"["}/head]    POSITION: Central Command
    {"["}head=2]{"["}/head]    Operator
    {"["}head=2]╚══════════════════════════╝{"["}/head]
    ╓———————————————————————————╖
    • Requested documentation: Objective completion report.
    • Documentation standard: NanoTrasen corporate documentation, "Objective completion report".
    • Address to send the documentation to: the Central Command fax.
    • Reason for the request: scheduled processing and review of the station objective.
    • Responsible: { $captain }
    • Position of the responsible person: station captain.
    • Time to carry out the order: 15 minutes.
    ╙———————————————————————————╜

    {"["}italic]NOTE: The countdown for station Command begins when this order is sent from the Central Command station fax. If this order is ignored, Central Command reserves the right to impose sanctions on certain station employees at its discretion.{"["}/italic]
    {"["}bold]   ————————<Place for stamps>————————{"["}/bold]
    ▶                                                                                                            ◀

centcom-paper-crew-shift-success-name = Crew transfer order — objective completed
centcom-paper-crew-shift-success =
    {"["}head=1]╔══════════════════╗{"["}/head]
    {"["}color=#1D651D]{"["}head=6]                ░░███░█████░█████░░░░░░{"["}/color]{"["}/head]
    {"["}color=#1D651D]{"["}head=6]                ░░██░░██░░░░██░░░░░░░░░{"["}/color]{"["}/head]
    {"["}color=#1D651D]{"["}head=6]                ░░█░░░██░░░░██░░░░░░█░░{"["}/color]{"["}/head]
    {"["}color=#1D651D]{"["}head=6]                ░░░░░░██░░░░██░░░░░██░░{"["}/color]{"["}/head]
    {"["}color=#1D651D]{"["}head=6]                ░░░░░░█████░█████░███░░{"["}/color]{"["}/head]

    {"["}head=1]╚══════════════════╝{"["}/head]
    {"["}head=2]╔══════════════════════════╗{"["}/head]
    {"["}head=2]   CREW TRANSFER{"["}/head]
    {"["}head=2]   ORDER{"["}/head]
    {"["}head=2]   ══════════════════════════ {"["}/head]
    {"["}head=2]{"["}/head]{"["}bold]    FORM:{"["}/bold] NT-CC-CMD-DCR
    {"["}head=2]{"["}/head]{"["}bold]    STATION:{"["}/bold] NT14-{ $station }
    {"["}head=2]{"["}/head]{"["}bold]    DATE:{"["}/bold] { $date }.
    {"["}head=2]{"["}/head]    ACCOUNTABLE PERSON: { $operator }
    {"["}head=2]{"["}/head]    POSITION: Central Command
    {"["}head=2]{"["}/head]    Operator
    {"["}head=2]╚══════════════════════════╝{"["}/head]
    ╓———————————————————————————╖
    • Order: carry out the station crew transfer procedure.
    • Reason for the order: the station objective was completed.
    • Verdict: the station objective is completed.
    • Station crew pay rate: 100%.
    • Reason for the rate: the station objective was completed.
    • ADDITIONALLY: -
    • Responsible: { $captain }
    • Position of the responsible person: station captain.
    • Time to carry out the order: immediately.
    ╙———————————————————————————╜

    {"["}italic]NOTE: Central Command requests must be handled with priority over the station's other paperwork. Ignoring Central Command paperwork may lead to the appropriate disciplinary action.{"["}/italic]
    {"["}bold]   ————————<Place for stamps>————————{"["}/bold]
    ▶                                                                                                            ◀

centcom-paper-crew-shift-fail-name = Crew transfer order — objective failed
centcom-paper-crew-shift-fail =
    {"["}head=1]╔══════════════════╗{"["}/head]
    {"["}color=#1D651D]{"["}head=6]                ░░███░█████░█████░░░░░░{"["}/color]{"["}/head]
    {"["}color=#1D651D]{"["}head=6]                ░░██░░██░░░░██░░░░░░░░░{"["}/color]{"["}/head]
    {"["}color=#1D651D]{"["}head=6]                ░░█░░░██░░░░██░░░░░░█░░{"["}/color]{"["}/head]
    {"["}color=#1D651D]{"["}head=6]                ░░░░░░██░░░░██░░░░░██░░{"["}/color]{"["}/head]
    {"["}color=#1D651D]{"["}head=6]                ░░░░░░█████░█████░███░░{"["}/color]{"["}/head]

    {"["}head=1]╚══════════════════╝{"["}/head]
    {"["}head=2]╔══════════════════════════╗{"["}/head]
    {"["}head=2]   CREW TRANSFER{"["}/head]
    {"["}head=2]   ORDER{"["}/head]
    {"["}head=2]   ══════════════════════════ {"["}/head]
    {"["}head=2]{"["}/head]{"["}bold]    FORM:{"["}/bold] NT-CC-CMD-DCR
    {"["}head=2]{"["}/head]{"["}bold]    STATION:{"["}/bold] NT14-{ $station }
    {"["}head=2]{"["}/head]{"["}bold]    DATE:{"["}/bold] { $date }.
    {"["}head=2]{"["}/head]    ACCOUNTABLE PERSON: { $operator }
    {"["}head=2]{"["}/head]    POSITION: Central Command
    {"["}head=2]{"["}/head]    Operator
    {"["}head=2]╚══════════════════════════╝{"["}/head]
    ╓———————————————————————————╖
    • Order: carry out the station crew transfer procedure.
    • Reason for the order: the station objective was declared failed.
    • Verdict: the station objective is failed.
    • Station crew pay rate: 0%.
    • Reason for the rate: the station objective was failed.
    • ADDITIONALLY: the base pay of station Command is cut by 20%.
    • Responsible: { $captain }
    • Position of the responsible person: station captain.
    • Time to carry out the order: immediately.
    ╙———————————————————————————╜

    {"["}italic]NOTE: This decision was made based on information about the objective received from the station or other reliable sources. The order is final and cannot be appealed by station employees. The base pay cut for station Command is final and can only be appealed after 6 months at the Human Resources Department, provided there are no other violations.{"["}/italic]
    {"["}bold]   ————————<Place for stamps>————————{"["}/bold]
    ▶                                                                                                            ◀

centcom-paper-frontier-inspector-reply-name = Reply to the Regional Frontier Inspector report
centcom-paper-frontier-inspector-reply =
    {"["}head=1]╔══════════════════╗{"["}/head]
    {"["}color=#1D651D]{"["}head=6]                ░░███░█████░█████░░░░░░{"["}/color]{"["}/head]
    {"["}color=#1D651D]{"["}head=6]                ░░██░░██░░░░██░░░░░░░░░{"["}/color]{"["}/head]
    {"["}color=#1D651D]{"["}head=6]                ░░█░░░██░░░░██░░░░░░█░░{"["}/color]{"["}/head]
    {"["}color=#1D651D]{"["}head=6]                ░░░░░░██░░░░██░░░░░██░░{"["}/color]{"["}/head]
    {"["}color=#1D651D]{"["}head=6]                ░░░░░░█████░█████░███░░{"["}/color]{"["}/head]

    {"["}head=1]╚══════════════════╝{"["}/head]
    {"["}head=2]╔══════════════════════════╗{"["}/head]
    {"["}head=2]   REPLY TO THE REGIONAL{"["}/head]
    {"["}head=2]   FRONTIER INSPECTOR REPORT{"["}/head]
    {"["}head=2]   ══════════════════════════ {"["}/head]
    {"["}head=2]{"["}/head]{"["}bold]    FORM:{"["}/bold] NT-CC-SED-ANS
    {"["}head=2]{"["}/head]{"["}bold]    STATION:{"["}/bold] NT14-{ $station }
    {"["}head=2]{"["}/head]{"["}bold]    DATE:{"["}/bold] { $date }.
    {"["}head=2]{"["}/head]    ACCOUNTABLE PERSON: { $operator }
    {"["}head=2]{"["}/head]    POSITION: Central Command
    {"["}head=2]{"["}/head]    Operator
    {"["}head=2]╚══════════════════════════╝{"["}/head]
    ╓———————————————————————————╖
    • Your latest report has been accepted and processed.
    • Based on the data provided, we have decided:
    • { $decision }
    • Responsible for overseeing the order: the Regional Frontier Inspector.
    • Deadline: immediately.
    ╙———————————————————————————╜

    {"["}italic]NOTE: This reply is based solely on data received through the legitimate "Regional Frontier Inspector report" form. If the Regional Frontier Inspector provides knowingly false information, station Command must report it to Central Command in accordance with the Regional Frontier Inspector Standard Operating Procedures.{"["}/italic]
    {"["}bold]   ————————<Place for stamps>————————{"["}/bold]
    ▶                                                                                                            ◀

centcom-paper-documentation-request-name = Station documentation request
centcom-paper-documentation-request =
    {"["}head=1]╔══════════════════╗{"["}/head]
    {"["}color=#1D651D]{"["}head=6]                ░░███░█████░█████░░░░░░{"["}/color]{"["}/head]
    {"["}color=#1D651D]{"["}head=6]                ░░██░░██░░░░██░░░░░░░░░{"["}/color]{"["}/head]
    {"["}color=#1D651D]{"["}head=6]                ░░█░░░██░░░░██░░░░░░█░░{"["}/color]{"["}/head]
    {"["}color=#1D651D]{"["}head=6]                ░░░░░░██░░░░██░░░░░██░░{"["}/color]{"["}/head]
    {"["}color=#1D651D]{"["}head=6]                ░░░░░░█████░█████░███░░{"["}/color]{"["}/head]

    {"["}head=1]╚══════════════════╝{"["}/head]
    {"["}head=2]╔══════════════════════════╗{"["}/head]
    {"["}head=2]   DOCUMENTATION REQUEST{"["}/head]
    {"["}head=2]   ══════════════════════════ {"["}/head]
    {"["}head=2]{"["}/head]{"["}bold]    FORM:{"["}/bold] NT-CC-CMD-REQ
    {"["}head=2]{"["}/head]{"["}bold]    STATION:{"["}/bold] NT14-{ $station }
    {"["}head=2]{"["}/head]{"["}bold]    DATE:{"["}/bold] { $date }.
    {"["}head=2]{"["}/head]    ACCOUNTABLE PERSON: { $operator }
    {"["}head=2]{"["}/head]    POSITION: Central Command
    {"["}head=2]{"["}/head]    Operator
    {"["}head=2]╚══════════════════════════╝{"["}/head]
    ╓———————————————————————————╖
    • Requested documentation: Station situation report, Objective completion report.
    • Documentation standard: NanoTrasen corporate documentation, "Station situation report", "Objective completion report".
    • Address to send the documentation to: the Central Command fax.
    • Reason for the request: processing station data, analysing station actions.
    • Responsible: station Command.
    • Time to carry out the order: 15 minutes.
    ╙———————————————————————————╜

    {"["}italic]NOTE: Central Command requests must be handled with priority over the station's other paperwork. Ignoring Central Command paperwork may lead to the appropriate disciplinary action.{"["}/italic]
    {"["}bold]   ————————<Place for stamps>————————{"["}/bold]
    ▶                                                                                                            ◀

centcom-paper-acting-captain-appointment-name = Order to appoint an Acting Station Captain
centcom-paper-acting-captain-appointment =
    {"["}head=1]╔══════════════════╗{"["}/head]
    {"["}color=#1D651D]{"["}head=6]                ░░███░█████░█████░░░░░░{"["}/color]{"["}/head]
    {"["}color=#1D651D]{"["}head=6]                ░░██░░██░░░░██░░░░░░░░░{"["}/color]{"["}/head]
    {"["}color=#1D651D]{"["}head=6]                ░░█░░░██░░░░██░░░░░░█░░{"["}/color]{"["}/head]
    {"["}color=#1D651D]{"["}head=6]                ░░░░░░██░░░░██░░░░░██░░{"["}/color]{"["}/head]
    {"["}color=#1D651D]{"["}head=6]                ░░░░░░█████░█████░███░░{"["}/color]{"["}/head]

    {"["}head=1]╚══════════════════╝{"["}/head]
    {"["}head=2]╔══════════════════════════╗{"["}/head]
    {"["}head=2]   ORDER TO APPOINT AN ACTING{"["}/head]
    {"["}head=2]   STATION CAPTAIN{"["}/head]
    {"["}head=2]   ══════════════════════════ {"["}/head]
    {"["}head=2]{"["}/head]{"["}bold]    FORM:{"["}/bold] NT-CC-CMD-DCR
    {"["}head=2]{"["}/head]{"["}bold]    STATION:{"["}/bold] NT14-{ $station }
    {"["}head=2]{"["}/head]{"["}bold]    DATE:{"["}/bold] { $date }.
    {"["}head=2]{"["}/head]    ACCOUNTABLE PERSON: { $operator }
    {"["}head=2]{"["}/head]    POSITION: Central Command
    {"["}head=2]{"["}/head]    Operator
    {"["}head=2]╚══════════════════════════╝{"["}/head]
    ╓———————————————————————————╖
    • Reason for the instructions: understaffing.
    • Station Command is ordered to convene the Council of Heads and then choose an Acting Station Captain.
    • Task of the Acting Captain: find replacements for all missing Heads of Staff.
    • Task after completion: draw up a document following the NanoTrasen corporate standard "Acting Captain appointment request" and send it to the Central Command fax.
    • Responsible: station Command.
    • Deadline: immediately.
    ╙———————————————————————————╜

    {"["}italic]NOTE: If Central Command does not receive the "Acting Captain appointment request" report while all other orders are carried out, the Acting Captain must be arrested under the "Mutiny" article. When a captain appointed by NanoTrasen arrives on the station, the current Acting Captain must fully give up their duties and authority, return all access they received, and return to the post they held before becoming Acting Captain.{"["}/italic]
    {"["}bold]   ————————<Place for stamps>————————{"["}/bold]
    ▶                                                                                                            ◀
