# PC Optimizer

Libreria di ottimizzazioni sicure per Windows 11, con interfaccia grafica.

- **Pulizia**: file temporanei, rapporti di errore, cache di Windows Update, vecchi componenti, Cestino.
- **Prestazioni**: alimentazione, animazioni, trasparenza, registrazione e modalità gioco, "Termina attività" dalla barra, condivisione degli aggiornamenti, ottimizzazione del disco.
- **Avvio automatico**: attiva o disattiva i programmi che partono con Windows.
- **Privacy e sicurezza**: suggerimenti sponsorizzati, ID pubblicità, telemetria, cronologia attività, posizione, estensioni dei file.
- **Riparazione**: punto di ripristino, DISM, SFC, cache DNS.
- **Da evitare**: consigli diffusi che non aiutano o fanno danni.

![La sezione Riparazione di PC Optimizer](docs/schermata.png)

## Installazione

1. Apri l'[ultima versione](https://github.com/MarcelloCroci/PCOptimizer/releases/latest).
2. Scarica `PCOptimizer-Setup-x.y.z.exe` e avvialo.

Serve Windows 11 a 64 bit. Non occorre installare .NET.

L'installer non ha una firma digitale, quindi SmartScreen può mostrare un avviso. Per continuare scegli **Ulteriori informazioni > Esegui comunque**, ma solo se hai scaricato il file da questa pagina.

**Aggiornare**: scarica e avvia l'installer nuovo, che sostituisce la versione precedente. La versione in uso è scritta in basso a sinistra nell'app.

**Disinstallare**: Impostazioni > App > App installate. Prima usa "Ripristina" sulle impostazioni che vuoi riportare com'erano: la disinstallazione non le annulla.

## Come protegge il PC

- Prima di cambiare un'impostazione salva il valore originale in `%LOCALAPPDATA%\PCOptimizer\backup.json`; "Ripristina" lo rimette.
- Prima di modificare Windows o eliminare file mostra un avviso e propone di creare un punto di ripristino.
- Se una modifica fallisce a metà, torna ai valori di partenza.
- La pulizia salta i file in uso e i collegamenti, e rifiuta cartelle personali o di sistema. I file temporanei recenti (24 ore) restano.
- I file eliminati con la pulizia **non** si possono recuperare.
- Chiede l'accesso amministratore solo quando serve. Non invia dati.

## Aggiungere un'ottimizzazione

Aggiungi una voce in `src/PCOptimizer.Core/Catalog.cs`: l'interfaccia la mostra da sola.

| Tipo | Quando usarlo |
|---|---|
| `RegistryFix` | Valori del registro (numeri o testo), reversibili |
| `CleanupFix` | Svuotare cartelle |
| `CommandFix` | Strumenti di Windows |

## Sviluppo

Serve .NET SDK 9.

- `dotnet test` esegue i test, che non cambiano le impostazioni reali del PC. Solo su GitHub Actions ogni impostazione viene applicata e ripristinata davvero.
- `pubblica.cmd` crea `dist\PCOptimizer.exe`.

### Pubblicare una nuova versione

Dopo aver caricato le modifiche su `main`, crea un tag con il nuovo numero:

```
git tag v1.0.1
git push origin v1.0.1
```

GitHub Actions esegue i test, prova l'installer e lo pubblica tra le release. Il numero nel tag diventa la versione dell'app.

Numeri: `1.0.1` per correzioni, `1.1.0` per nuove funzioni, `2.0.0` per cambiamenti importanti.
