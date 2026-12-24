# RISLO LAB · ACR Pilot

**0.4.0-rc3 · Windows 11 x64 · Verifica sul dispositivo in sospeso**

ACR Pilot controlla la configurazione grafica locale di Assetto Corsa Rally. Il profilo rapido modifica una voce a gioco chiuso con anteprima, copia originale, verifica dopo la scrittura e ripristino. La schermata principale monitora il file anche quando è ridotta a icona. L'installazione da sola lascia intatto il gioco.

[Guida rapida](docs/GUIDA.txt) · [Audit e criteri di accettazione](docs/AUDIT.md) · [Test eseguiti](docs/esiti.txt)

## Cosa aspettarsi

- **Profilo rapido**. Scala di rendering ridotta di cinque punti oppure texture aumentate di un livello nei casi supportati. È una proposta da verificare sul proprio dispositivo.
- **Verifica**. Valori iniziali e correnti, ricevuta della modifica, confronto SHA-256 e riepilogo copiabile. Le prove 0.2 e 0.3 sono leggibili come dati storici.
- **Durante il gioco**. Ogni quattro secondi in dashboard vengono controllati lo stato del gioco e i dati salvati. L'identificativo telemetrico della speciale è sperimentale. Più speciali o mod possono fornire gli stessi dati o nessun dato.
- **Cambi mappa**. Resta impostato un unico profilo. Il programma segnala le differenze osservate. Nessuna riscrittura automatica in gara, nessuna classificazione affidabile delle mod, nessun servizio all'avvio.
- **Misurazione facoltativa**. Un minuto durante la guida con Intel PresentMon o confronto interno facoltativo. L'esito riguarda le chiamate Present. Nessun vantaggio di prestazioni è certificato.

## Verifica su Windows

[GitHub Actions](https://github.com/Rislo5/RISLO-LAB---ACR-PILOT/actions/workflows/windows.yml) verifica automaticamente ogni aggiornamento di main. Include controlli di compilazione ripetibile, firma del componente Intel, installazione isolata, clic WinForms su un file di prova, monitor minimizzato e acquisizione Direct3D sintetica. Controllare il risultato del commit usato. Il runner Windows Server non esegue il gioco.

La schermata principale indica il consumo di Pilot. Il registro del file segnala anche attività fra due controlli. Con **Segna cambio mappa** si può annotare un passaggio ambiguo. **Copia stato** include anche il modello del PC e la scheda video del display se rilevati. Controllare il testo prima di condividerlo.

## Compilazione da sorgente

Usare una cartella di lavoro pulita, PowerShell 7.5.4 con Roslyn e i riferimenti .NET Framework 4.8. La build scarica il binario Intel dal rilascio ufficiale solo se manca e ne verifica l'impronta. In alternativa specificare il percorso assoluto con il parametro -PresentMon. Il programma di installazione risultante funziona offline.

~~~powershell
pwsh -NoProfile -File ./Build.ps1 -Test
~~~

Per riferimenti in una cartella diversa specificare -Refs con la sottocartella build/.NETFramework/v4.8 del pacchetto Microsoft.NETFramework.ReferenceAssemblies.net48 1.0.3. Il setup si trova in out/ACR-Pilot-Setup-0.4.0-rc3.exe. La build non firma gli eseguibili. Verificare sempre origine e impronta prima di eseguire. Non aggirare le protezioni di Windows.

## Gestione del progetto

Unico manutentore e autore dei commit ammesso per questo progetto personale, [Rislo5](https://github.com/Rislo5). Non si accettano contributi di codice esterni. Nessuna licenza open source concessa per il codice originale. Restano valide le condizioni GitHub e le licenze dei terzi.

Intel PresentMon 2.6.1 conserva il proprio [avviso e licenza](third-party/LICENZA-PresentMon.txt). Assetto Corsa Rally e i marchi citati appartengono ai rispettivi titolari. Progetto indipendente. Nessun dato del gioco o tracciato viene distribuito nel repository.
