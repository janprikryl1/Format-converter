/* Propojení rozhraní: příkazy, klávesy, dialogy a zprávy z backendu. */

window.AF = window.AF || {};

(function (AF) {
    'use strict';

    var THEME_KEY = 'anyformat.theme';

    var engine = { available: false, preparing: false, version: '', path: '', source: 'none' };
    var session = null;
    var isConverting = false;

    var dom = {};

    document.addEventListener('DOMContentLoaded', function () {
        cacheDom();
        applyStoredTheme();

        AF.queue.init();
        AF.inspector.init();

        AF.queue.onChange(refreshChrome);
        AF.inspector.onChange(refreshChrome);

        bindCommands();
        bindKeyboard();
        bindDragAndDrop();
        bindDialogs();
        registerIpcHandlers();

        AF.ipc.connect();
        AF.ipc.send('get_app_info');
        refreshChrome();
    });

    function cacheDom() {
        dom.engine = document.getElementById('engine');
        dom.engineLabel = document.getElementById('engine-label');
        dom.statusText = document.getElementById('status-text');
        dom.statusProgress = document.getElementById('status-progress');
        dom.statusProgressValue = dom.statusProgress.querySelector('.progress__value');
        dom.convert = document.querySelector('[data-command="convert"]');
        dom.cancel = document.querySelector('[data-command="cancel"]');
        dom.editTags = document.querySelector('[data-command="edit-tags"]');
        dom.removeSelected = document.querySelector('[data-command="remove-selected"]');
        dom.version = document.getElementById('app-version');
        dom.toast = document.getElementById('toast');
        dom.inspector = document.querySelector('.inspector');
        dom.queue = document.getElementById('queue');

        dom.dialogs = {
            tags: document.getElementById('dialog-tags'),
            engine: document.getElementById('dialog-engine'),
            details: document.getElementById('dialog-details')
        };
    }

    /* ---------- Vzhled ---------- */

    function applyStoredTheme() {
        var stored = null;
        try {
            stored = localStorage.getItem(THEME_KEY);
        } catch (error) {
            stored = null;
        }

        var prefersDark = window.matchMedia && window.matchMedia('(prefers-color-scheme: dark)').matches;
        setTheme(stored || (prefersDark ? 'dark' : 'light'), false);
    }

    function setTheme(theme, persist) {
        document.documentElement.setAttribute('data-theme', theme);

        if (persist !== false) {
            try {
                localStorage.setItem(THEME_KEY, theme);
            } catch (error) {
                /* V režimu bez úložiště zůstane volba jen pro toto spuštění. */
            }
        }

        var icon = document.getElementById('theme-icon');
        if (!icon) return;

        icon.innerHTML = theme === 'dark'
            ? '<path d="M13.5 9.6A5.6 5.6 0 0 1 6.4 2.5 5.8 5.8 0 1 0 13.5 9.6z"/>'
            : '<circle cx="8" cy="8" r="3.25"/><path d="M8 1.5v1.6M8 12.9v1.6M1.5 8h1.6M12.9 8h1.6M3.4 3.4l1.1 1.1M11.5 11.5l1.1 1.1M12.6 3.4l-1.1 1.1M4.5 11.5l-1.1 1.1"/>';
    }

    /* ---------- Příkazy ---------- */

    var commands = {
        'add-files': function () { AF.ipc.send('pick_files'); },
        'add-folder': function () { AF.ipc.send('pick_folder'); },
        'pick-output': function () { AF.ipc.send('pick_output_folder'); },
        'remove-selected': function () { AF.queue.removeSelected(); },
        'clear-finished': function () { AF.queue.clearFinished(); },
        'edit-tags': openTagsDialog,
        'convert': startConversion,
        'cancel': function () { AF.ipc.send('cancel_conversion'); },
        'toggle-theme': function () {
            var current = document.documentElement.getAttribute('data-theme');
            setTheme(current === 'dark' ? 'light' : 'dark', true);
        }
    };

    function bindCommands() {
        document.addEventListener('click', function (event) {
            var trigger = event.target.closest('[data-command]');
            if (!trigger || trigger.disabled) return;

            var command = commands[trigger.dataset.command];
            if (command) command();
        });

        dom.engine.addEventListener('click', function () {
            openEngineDialog();
        });
    }

    function bindKeyboard() {
        document.addEventListener('keydown', function (event) {
            var modifier = event.ctrlKey || event.metaKey;
            var inField = event.target.matches('input, textarea, select');

            if (modifier && event.key.toLowerCase() === 'o') {
                event.preventDefault();
                commands[event.shiftKey ? 'add-folder' : 'add-files']();
                return;
            }

            if (modifier && event.key === 'Enter') {
                event.preventDefault();
                startConversion();
                return;
            }

            if (modifier && event.key.toLowerCase() === 'a' && !inField) {
                event.preventDefault();
                AF.queue.selectAll();
                return;
            }

            if (event.key === 'Escape' && isConverting) {
                AF.ipc.send('cancel_conversion');
                return;
            }

            if (inField) return;

            if (event.key === 'Delete' || event.key === 'Backspace') {
                event.preventDefault();
                AF.queue.removeSelected();
            } else if (event.key === 'ArrowDown') {
                event.preventDefault();
                AF.queue.moveSelection(1);
            } else if (event.key === 'ArrowUp') {
                event.preventDefault();
                AF.queue.moveSelection(-1);
            } else if (event.key === 'F2') {
                event.preventDefault();
                openTagsDialog();
            }
        });

        // Okno aplikace se nepřibližuje jako webová stránka.
        document.addEventListener('wheel', function (event) {
            if (event.ctrlKey) event.preventDefault();
        }, { passive: false });

        document.addEventListener('dragover', function (event) {
            event.preventDefault();
        });

        document.addEventListener('drop', function (event) {
            event.preventDefault();
        });

        dom.inspector.addEventListener('change', function () {
            refreshChrome();
        });
    }

    function bindDragAndDrop() {
        var depth = 0;

        dom.queue.addEventListener('dragenter', function (event) {
            event.preventDefault();
            depth++;
            dom.queue.classList.add('queue--dragover');
        });

        dom.queue.addEventListener('dragover', function (event) {
            event.preventDefault();
        });

        dom.queue.addEventListener('dragleave', function () {
            depth = Math.max(0, depth - 1);
            if (depth === 0) dom.queue.classList.remove('queue--dragover');
        });

        dom.queue.addEventListener('drop', function (event) {
            event.preventDefault();
            depth = 0;
            dom.queue.classList.remove('queue--dragover');

            var paths = [];
            var files = event.dataTransfer ? event.dataTransfer.files : null;

            for (var i = 0; files && i < files.length; i++) {
                if (files[i].path) paths.push(files[i].path);
            }

            if (paths.length > 0) {
                AF.ipc.send('add_paths', paths);
                return;
            }

            // Systémový WebView nepředává skutečné cesty, proto nabídneme dialog.
            toast('Přetažení v tomto okně nepředá cestu k souboru – otevírám výběr souborů.');
            AF.ipc.send('pick_files');
        });
    }

    /* ---------- Zprávy z backendu ---------- */

    function registerIpcHandlers() {
        AF.ipc.on('app_info', function (data) {
            if (!data) return;

            document.documentElement.setAttribute('data-os', data.os || 'windows');
            dom.version = document.getElementById('app-version');
            if (dom.version) dom.version.textContent = data.version ? 'verze ' + data.version : '';
            updateEngine(data.ffmpeg);
        });

        AF.ipc.on('ffmpeg_status', function (data, response) {
            if (response && response.success === false) {
                engine.preparing = false;
                setEngineState('missing', 'Engine chybí');
                toast(response.error);
                return;
            }
            updateEngine(data);
        });

        AF.ipc.on('ffmpeg_preparation', function (data) {
            if (!data) return;
            engine.preparing = true;
            setEngineState('working', 'Příprava enginu ' + data.progress + ' %');
            setStatus(data.message);
        });

        AF.ipc.on('files_added', function (files) {
            if (!files || files.length === 0) return;

            var added = AF.queue.add(files, AF.inspector.format());
            var skipped = files.length - added;

            if (skipped > 0) {
                toast(skipped + ' ' + AF.catalog.plural(skipped, 'soubor už ve frontě byl',
                    'soubory už ve frontě byly', 'souborů už ve frontě bylo'));
            }
        });

        AF.ipc.on('file_details', function (file) {
            if (file) AF.queue.patch(file.id, { info: file.info, tags: file.tags });
        });

        AF.ipc.on('files_rejected', function (data) {
            toast(data && data.message ? data.message : 'Žádný podporovaný soubor.');
        });

        AF.ipc.on('output_folder', function (data) {
            if (data && data.folder) AF.inspector.setOutputFolder(data.folder);
        });

        AF.ipc.on('conversion_waiting', function (data) {
            setStatus(data && data.message ? data.message : 'Čekám na engine…');
        });

        AF.ipc.on('conversion_started', function (data) {
            setConverting(true);
            setStatus('Převádím ' + data.total + ' ' +
                AF.catalog.plural(data.total, 'soubor', 'soubory', 'souborů') +
                ' · ' + data.workers + '× současně');
        });

        AF.ipc.on('file_progress', function (update) {
            if (!update) return;

            // Opožděné hlášení průběhu nesmí vrátit hotovou položku zpět do stavu „převádí se“.
            var current = AF.queue.get(update.fileId);
            if (!current || AF.queue.isFinished(current)) return;

            AF.queue.patch(update.fileId, {
                status: update.status,
                progress: update.progress,
                speed: update.speed,
                currentTime: update.currentTime
            });
        });

        AF.ipc.on('file_completed', function (data) {
            AF.queue.patch(data.fileId, {
                status: 'completed',
                progress: 100,
                outputPath: data.outputPath,
                error: null
            });
        });

        AF.ipc.on('file_failed', function (data) {
            AF.queue.patch(data.fileId, { status: 'error', progress: 0, error: data.error });
        });

        AF.ipc.on('file_cancelled', function (data) {
            AF.queue.patch(data.fileId, { status: 'cancelled', progress: 0 });
        });

        AF.ipc.on('conversion_finished', function (summary) {
            setConverting(false);

            var parts = [];
            if (summary.cancelled) parts.push('Přerušeno');
            parts.push('hotovo ' + summary.completed);
            if (summary.failed > 0) parts.push('chyb ' + summary.failed);
            if (summary.elapsed) parts.push('za ' + summary.elapsed);

            setStatus(parts.join(' · '));
        });

        AF.ipc.on('conversion_rejected', function (data, response) {
            toast((response && response.error) || 'Převod už běží.');
        });

        AF.ipc.on('conversion_failed', function (data, response) {
            setConverting(false);
            var message = (response && response.error) || 'Převod se nepodařilo spustit.';
            setStatus(message);
            toast(message);
        });
    }

    function updateEngine(status) {
        if (!status) return;

        engine.available = !!status.isAvailable;
        engine.preparing = !!status.isPreparing;
        engine.version = status.version || '';
        engine.path = status.path || '';
        engine.source = status.source || 'none';

        if (engine.available) {
            setEngineState('ready', 'FFmpeg ' + (engine.version || 'připraven'));
        } else if (engine.preparing) {
            setEngineState('working', 'Připravuji engine…');
        } else {
            setEngineState('missing', 'Engine chybí');
        }

        refreshEngineDialog();
        refreshChrome();
    }

    function setEngineState(state, label) {
        dom.engine.dataset.state = state;
        dom.engineLabel.textContent = label;
    }

    /* ---------- Stavový řádek a aktivní prvky ---------- */

    function refreshChrome() {
        var items = AF.queue.all();
        var selected = AF.queue.selected();

        var completed = items.filter(function (item) { return item.status === 'completed'; }).length;
        var failed = items.filter(function (item) { return item.status === 'error'; }).length;

        dom.removeSelected.disabled = selected.length === 0 || isConverting;
        dom.editTags.disabled = selected.length === 0 || isConverting;
        dom.convert.disabled = isConverting || AF.queue.pending().length === 0;

        if (isConverting) {
            updateOverallProgress();
            return;
        }

        if (items.length === 0) {
            setStatus(engine.available || engine.preparing ? 'Připraveno' : 'Engine FFmpeg zatím není k dispozici');
            return;
        }

        var summary = items.length + ' ' +
            AF.catalog.plural(items.length, 'soubor', 'soubory', 'souborů');

        if (selected.length > 0) summary += ' · vybráno ' + selected.length;
        if (completed > 0) summary += ' · hotovo ' + completed;
        if (failed > 0) summary += ' · chyb ' + failed;

        setStatus(summary);
    }

    function updateOverallProgress() {
        if (!session) return;

        var done = 0;
        var fraction = 0;

        session.ids.forEach(function (id) {
            var item = AF.queue.get(id);
            if (!item) return;

            if (item.status === 'completed' || item.status === 'error' || item.status === 'cancelled') {
                done++;
            } else if (item.status === 'converting' && item.progress > 0) {
                fraction += item.progress / 100;
            }
        });

        var percent = Math.min(100, Math.round((done + fraction) / session.ids.length * 100));
        dom.statusProgressValue.style.width = percent + '%';

        var remaining = session.ids.length - done;
        setStatus('Převádím · zbývá ' + remaining + ' z ' + session.ids.length + ' · ' + percent + ' %');
    }

    function setStatus(text) {
        if (text) dom.statusText.textContent = text;
    }

    function setConverting(active) {
        isConverting = active;
        AF.queue.setLocked(active);
        dom.cancel.hidden = !active;
        dom.statusProgress.hidden = !active;

        if (!active) {
            session = null;
            dom.statusProgressValue.style.width = '0';
        }

        AF.queue.render();
    }

    /* ---------- Převod ---------- */

    function startConversion() {
        if (isConverting) return;

        var pending = AF.queue.pending();
        if (pending.length === 0) {
            toast('Ve frontě nejsou žádné soubory k převodu.');
            return;
        }

        if (AF.inspector.needsOutputFolder()) {
            toast('Vyberte cílovou složku, nebo zapněte ukládání vedle zdroje.');
            AF.ipc.send('pick_output_folder');
            return;
        }

        AF.queue.resetForConversion();

        session = {
            ids: pending.map(function (item) { return item.id; })
        };

        setConverting(true);
        setStatus(engine.available ? 'Spouštím převod…' : 'Čekám na dokončení přípravy enginu…');

        AF.ipc.send('start_conversion', {
            files: pending.map(function (item) {
                return {
                    id: item.id,
                    path: item.path,
                    targetFormat: item.target,
                    tags: item.tagOverride
                };
            }),
            settings: AF.inspector.settings()
        });
    }

    /* ---------- Dialogy ---------- */

    var TAG_FIELDS = ['title', 'artist', 'albumartist', 'album', 'track', 'disc', 'year', 'genre', 'composer', 'comment'];

    function bindDialogs() {
        dom.dialogs.tags.addEventListener('close', function () {
            if (dom.dialogs.tags.returnValue === 'save') saveTags();
        });

        dom.dialogs.engine.addEventListener('close', function () {
            var action = dom.dialogs.engine.returnValue;
            if (action === 'pick') AF.ipc.send('pick_ffmpeg');
            if (action === 'download') AF.ipc.send('prepare_ffmpeg');
        });
    }

    function openTagsDialog() {
        var selected = AF.queue.selected();
        if (selected.length === 0) return;

        var source = selected[0].tagOverride || selected[0].tags || {};

        TAG_FIELDS.forEach(function (field) {
            var input = document.getElementById('tag-' + field);
            if (!input) return;

            var key = field === 'albumartist' ? 'albumArtist' : field;
            input.value = selected.length === 1 ? (source[key] || '') : '';
            input.placeholder = selected.length === 1 ? '' : 'beze změny';
        });

        document.getElementById('tags-note').textContent = selected.length === 1
            ? selected[0].name
            : 'Vyplněné položky se použijí u ' + selected.length + ' vybraných souborů.';

        dom.dialogs.tags.returnValue = '';
        dom.dialogs.tags.showModal();
    }

    function saveTags() {
        var selected = AF.queue.selected();
        if (selected.length === 0) return;

        var edits = {};
        var touched = false;

        TAG_FIELDS.forEach(function (field) {
            var input = document.getElementById('tag-' + field);
            if (!input) return;

            var value = input.value.trim();
            if (value === '') return;

            edits[field === 'albumartist' ? 'albumArtist' : field] = value;
            touched = true;
        });

        if (!touched) return;

        selected.forEach(function (item) {
            var merged = Object.assign({}, item.tags || {}, item.tagOverride || {}, edits);
            AF.queue.patch(item.id, { tagOverride: merged, tags: merged });
        });

        toast('Tagy se použijí při nejbližším převodu.');
    }

    function openEngineDialog() {
        refreshEngineDialog();
        dom.dialogs.engine.returnValue = '';
        dom.dialogs.engine.showModal();
    }

    function refreshEngineDialog() {
        var sources = {
            none: 'nenalezeno',
            custom: 'vlastní cesta',
            bundled: 'stažený engine aplikace',
            systemPath: 'systémová PATH'
        };

        setText('engine-state', engine.available
            ? 'připraven'
            : engine.preparing ? 'probíhá příprava' : 'není k dispozici');
        setText('engine-version', engine.version || '—');
        setText('engine-source', sources[engine.source] || '—');
        setText('engine-path', engine.path || '—');
    }

    function setText(id, text) {
        var element = document.getElementById(id);
        if (element) element.textContent = text;
    }

    function showDetails(item) {
        var list = document.getElementById('details-list');
        list.textContent = '';

        var rows = [
            ['Název', item.name],
            ['Umístění', item.path],
            ['Druh', { video: 'video', audio: 'zvuk', image: 'obrázek' }[item.kind] || 'jiný'],
            ['Velikost', item.formattedSize],
            ['Cílový formát', (item.target || '').toUpperCase()]
        ];

        if (item.info) {
            if (item.info.duration) rows.push(['Délka', item.info.duration]);
            if (item.info.width) rows.push(['Rozlišení', item.info.width + ' × ' + item.info.height]);
            if (item.info.videoCodec) rows.push(['Kodek obrazu', item.info.videoCodec]);
            if (item.info.audioCodec) rows.push(['Kodek zvuku', item.info.audioCodec]);
            if (item.info.sampleRate) rows.push(['Vzorkování', (item.info.sampleRate / 1000) + ' kHz']);
            if (item.info.bitDepth) rows.push(['Bitová hloubka', item.info.bitDepth + ' bitů']);
            if (item.info.channels) rows.push(['Kanály', item.info.channels]);
            if (item.info.bitrate) rows.push(['Datový tok', item.info.bitrate + ' kb/s']);
            rows.push(['Obal albumu', item.info.hasCoverArt ? 'ano' : 'ne']);
        }

        var tags = item.tagOverride || item.tags;
        if (tags) {
            [['Interpret', 'artist'], ['Album', 'album'], ['Název skladby', 'title'],
                ['Skladba', 'track'], ['Rok', 'year'], ['Žánr', 'genre']].forEach(function (pair) {
                if (tags[pair[1]]) rows.push([pair[0], tags[pair[1]]]);
            });
        }

        if (item.outputPath) rows.push(['Výsledek', item.outputPath]);
        if (item.error) rows.push(['Chyba', item.error]);

        rows.forEach(function (pair) {
            var row = document.createElement('div');
            row.className = 'info-row';

            var term = document.createElement('dt');
            term.textContent = pair[0];

            var value = document.createElement('dd');
            value.className = 'selectable';
            value.textContent = pair[1];
            value.title = pair[1];

            row.append(term, value);
            list.appendChild(row);
        });

        dom.dialogs.details.showModal();
    }

    /* ---------- Krátká oznámení ---------- */

    var toastTimer = null;

    function toast(message) {
        if (!message) return;

        dom.toast.textContent = message;
        dom.toast.classList.add('toast--visible');

        clearTimeout(toastTimer);
        toastTimer = setTimeout(function () {
            dom.toast.classList.remove('toast--visible');
        }, 4200);
    }

    AF.details = { show: showDetails };
    AF.toast = toast;
})(window.AF);
