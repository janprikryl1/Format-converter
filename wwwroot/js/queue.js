/* Fronta souborů: datový model, vykreslení seznamu a výběr řádků. */

window.AF = window.AF || {};

(function (AF) {
    'use strict';

    var STATUS_LABELS = {
        queued: 'Ve frontě',
        waiting: 'Čeká na engine',
        converting: 'Převádí se',
        completed: 'Hotovo',
        error: 'Chyba',
        cancelled: 'Zrušeno'
    };

    var items = [];
    var selection = new Set();
    var rowsById = new Map();
    var listeners = [];

    // Během převodu se nesmí odebírat položky, které backend právě zpracovává.
    var locked = false;

    var elements = {};

    function init() {
        elements.rows = document.getElementById('rows');
        elements.empty = document.getElementById('empty');
        elements.body = document.getElementById('queue-body');

        elements.rows.addEventListener('mousedown', onRowMouseDown);
        elements.rows.addEventListener('dblclick', onRowDoubleClick);
        elements.rows.addEventListener('click', onRowClick);
        elements.rows.addEventListener('change', onTargetChange);
    }

    function onChange(callback) {
        listeners.push(callback);
    }

    function notify() {
        listeners.forEach(function (callback) {
            callback();
        });
    }

    function get(id) {
        return items.find(function (item) {
            return item.id === id;
        });
    }

    function pendingItems() {
        return items.filter(function (item) {
            return item.status !== 'completed' && item.status !== 'converting';
        });
    }

    function add(incoming, defaultTarget) {
        var known = new Set(items.map(function (item) {
            return item.path.toLowerCase();
        }));

        var added = 0;

        incoming.forEach(function (file) {
            if (known.has(file.path.toLowerCase())) return;
            known.add(file.path.toLowerCase());

            items.push({
                id: file.id,
                path: file.path,
                name: file.name,
                size: file.size,
                formattedSize: file.formattedSize,
                extension: file.extension,
                kind: file.kind || 'other',
                info: file.info || null,
                tags: file.tags || null,
                tagOverride: null,
                target: resolveTarget(file.kind, defaultTarget),
                status: 'queued',
                progress: 0,
                speed: '',
                currentTime: '',
                outputPath: null,
                error: null
            });

            added++;
        });

        render();
        return added;
    }

    /** Výchozí cíl: zvolený formát, pokud jej daný druh souboru umí, jinak první vhodný. */
    function resolveTarget(kind, preferred) {
        var allowed = AF.catalog.targetsFor(kind);
        var match = allowed.some(function (format) {
            return format.id === preferred;
        });

        return match ? preferred : allowed[0].id;
    }

    function applyTargetToAll(format) {
        items.forEach(function (item) {
            if (item.status === 'converting' || item.status === 'completed') return;
            item.target = resolveTarget(item.kind, format);
        });

        render();
    }

    function isFinished(item) {
        return item.status === 'completed' || item.status === 'error' || item.status === 'cancelled';
    }

    function setLocked(value) {
        locked = !!value;
    }

    function remove(ids) {
        var removing = new Set(ids.filter(function (id) {
            var item = get(id);
            return item && (!locked || isFinished(item));
        }));
        if (removing.size === 0) return;

        items = items.filter(function (item) {
            return !removing.has(item.id);
        });
        removing.forEach(function (id) {
            selection.delete(id);
        });
        render();
    }

    function removeSelected() {
        remove(Array.from(selection));
    }

    function clearFinished() {
        remove(items
            .filter(function (item) {
                return item.status === 'completed';
            })
            .map(function (item) {
                return item.id;
            }));
    }

    function clear() {
        items = [];
        selection.clear();
        render();
    }

    function patch(id, changes) {
        var item = get(id);
        if (!item) return;

        Object.keys(changes).forEach(function (key) {
            item[key] = changes[key];
        });

        var row = rowsById.get(id);
        if (!row) {
            render();
            return;
        }

        if ('info' in changes || 'tags' in changes) {
            renderInfoCells(row, item);
        }

        // Během převodu už cílový formát měnit nelze – dávka je odeslána.
        var target = row.querySelector('[data-role="target"]');
        if (target) {
            target.disabled = item.status === 'converting' || item.status === 'completed';
        }

        renderStatusCell(row, item);
        renderActionCells(row, item);
        notify();
    }

    function resetForConversion() {
        items.forEach(function (item) {
            if (item.status === 'completed' || item.status === 'converting') return;

            item.status = 'queued';
            item.progress = 0;
            item.speed = '';
            item.error = null;
            item.outputPath = null;
        });

        render();
    }

    /* ---------- Vykreslení ---------- */

    function render() {
        var fragment = document.createDocumentFragment();
        rowsById.clear();

        items.forEach(function (item) {
            var row = buildRow(item);
            rowsById.set(item.id, row);
            fragment.appendChild(row);
        });

        elements.rows.textContent = '';
        elements.rows.appendChild(fragment);
        elements.empty.hidden = items.length > 0;
        notify();
    }

    function buildRow(item) {
        var row = document.createElement('div');
        row.className = 'row';
        row.dataset.id = item.id;
        row.setAttribute('aria-selected', selection.has(item.id) ? 'true' : 'false');

        var name = cell('cell cell--name');
        name.innerHTML = AF.catalog.icon(item.kind);
        var label = document.createElement('span');
        label.className = 'cell__name';
        label.textContent = item.name;
        label.title = item.path;
        name.appendChild(label);

        var properties = cell('cell cell--muted');
        var duration = cell('cell cell--muted cell--numeric');
        var size = cell('cell cell--muted cell--numeric');
        size.textContent = item.formattedSize;

        var target = cell('cell');
        target.appendChild(buildTargetSelect(item));

        var status = cell('cell');
        var actions = cell('cell cell--actions');

        row.append(name, properties, duration, size, target, status, actions);

        renderInfoCells(row, item);
        renderStatusCell(row, item);
        renderActionCells(row, item);

        return row;
    }

    function cell(className) {
        var element = document.createElement('div');
        element.className = className;
        return element;
    }

    function buildTargetSelect(item) {
        var select = document.createElement('select');
        select.className = 'select select--inline';
        select.dataset.role = 'target';
        select.disabled = item.status === 'converting' || item.status === 'completed';

        AF.catalog.targetsFor(item.kind).forEach(function (format) {
            var option = document.createElement('option');
            option.value = format.id;
            option.textContent = format.label;
            if (format.id === item.target) option.selected = true;
            select.appendChild(option);
        });

        return select;
    }

    function renderInfoCells(row, item) {
        var properties = row.children[1];
        var duration = row.children[2];

        properties.textContent = item.info ? item.info.summary : '';
        properties.title = properties.textContent;
        duration.textContent = item.info ? item.info.duration : '';
    }

    function renderStatusCell(row, item) {
        var container = row.children[5];
        container.textContent = '';

        var status = document.createElement('div');
        status.className = 'status';

        if (item.status === 'converting') {
            var bar = document.createElement('div');
            bar.className = 'progress' + (item.progress < 0 ? ' progress--indeterminate' : '');
            var value = document.createElement('div');
            value.className = 'progress__value';
            value.style.width = (item.progress < 0 ? 35 : item.progress) + '%';
            bar.appendChild(value);

            var text = document.createElement('span');
            text.className = 'status__value';
            text.textContent = item.progress < 0
                ? (item.speed || '…')
                : Math.round(item.progress) + ' %';

            status.append(bar, text);
        } else {
            var label = document.createElement('span');
            label.className = 'status__text';
            label.textContent = STATUS_LABELS[item.status] || item.status;

            if (item.status === 'completed') {
                status.classList.add('status--done');
            } else if (item.status === 'error') {
                status.classList.add('status--error');
                label.textContent = item.error ? 'Chyba: ' + item.error : 'Chyba';
                label.title = item.error || '';
            }

            status.appendChild(label);
        }

        container.appendChild(status);
    }

    function renderActionCells(row, item) {
        var container = row.children[6];
        container.textContent = '';

        if (item.status === 'completed' && item.outputPath) {
            container.appendChild(iconButton('open', 'Otevřít výsledek',
                '<path d="M6.5 4.5l5 3.5-5 3.5z"/>'));
            container.appendChild(iconButton('reveal', 'Zobrazit ve složce',
                '<path d="M1.75 4.25h4l1.5 2h7v6.5a1 1 0 0 1-1 1h-11a1 1 0 0 1-1-1z"/>'));
            return;
        }

        if (item.status !== 'converting' && (!locked || isFinished(item))) {
            container.appendChild(iconButton('remove', 'Odebrat z fronty',
                '<path d="M4 4l8 8M12 4l-8 8"/>'));
        }
    }

    function iconButton(action, title, path) {
        var button = document.createElement('button');
        button.className = 'button button--quiet button--icon';
        button.dataset.rowAction = action;
        button.title = title;
        button.innerHTML = '<svg class="icon icon--sm" viewBox="0 0 16 16">' + path + '</svg>';
        return button;
    }

    /* ---------- Výběr ---------- */

    var lastClickedId = null;

    function onRowMouseDown(event) {
        var row = event.target.closest('.row');
        if (!row) return;
        if (event.target.closest('button, select')) return;

        var id = row.dataset.id;

        if (event.shiftKey && lastClickedId) {
            selectRange(lastClickedId, id);
        } else if (event.ctrlKey || event.metaKey) {
            toggle(id);
            lastClickedId = id;
        } else {
            selection.clear();
            selection.add(id);
            lastClickedId = id;
        }

        refreshSelection();
    }

    function onRowClick(event) {
        var button = event.target.closest('[data-row-action]');
        if (!button) return;

        var row = button.closest('.row');
        var item = get(row.dataset.id);
        if (!item) return;

        var action = button.dataset.rowAction;

        if (action === 'open' && item.outputPath) {
            AF.ipc.send('open_file', item.outputPath);
        } else if (action === 'reveal' && item.outputPath) {
            AF.ipc.send('reveal_file', item.outputPath);
        } else if (action === 'remove') {
            remove([item.id]);
        }
    }

    function onRowDoubleClick(event) {
        var row = event.target.closest('.row');
        if (!row || event.target.closest('button, select')) return;

        var item = get(row.dataset.id);
        if (item) AF.details.show(item);
    }

    function onTargetChange(event) {
        var select = event.target;
        if (select.dataset.role !== 'target') return;

        var row = select.closest('.row');
        var item = get(row.dataset.id);
        if (!item) return;

        item.target = select.value;
        notify();
    }

    function toggle(id) {
        if (selection.has(id)) {
            selection.delete(id);
        } else {
            selection.add(id);
        }
    }

    function selectRange(fromId, toId) {
        var fromIndex = indexOf(fromId);
        var toIndex = indexOf(toId);
        if (fromIndex < 0 || toIndex < 0) return;

        var start = Math.min(fromIndex, toIndex);
        var end = Math.max(fromIndex, toIndex);

        selection.clear();
        for (var i = start; i <= end; i++) {
            selection.add(items[i].id);
        }
    }

    function indexOf(id) {
        return items.findIndex(function (item) {
            return item.id === id;
        });
    }

    function selectAll() {
        items.forEach(function (item) {
            selection.add(item.id);
        });
        refreshSelection();
    }

    function moveSelection(offset) {
        if (items.length === 0) return;

        var current = lastClickedId ? indexOf(lastClickedId) : -1;
        var next = Math.max(0, Math.min(items.length - 1, current + offset));
        if (current < 0) next = 0;

        selection.clear();
        selection.add(items[next].id);
        lastClickedId = items[next].id;
        refreshSelection();

        var row = rowsById.get(items[next].id);
        if (row) row.scrollIntoView({ block: 'nearest' });
    }

    function refreshSelection() {
        rowsById.forEach(function (row, id) {
            row.setAttribute('aria-selected', selection.has(id) ? 'true' : 'false');
        });
        notify();
    }

    function selectedItems() {
        return items.filter(function (item) {
            return selection.has(item.id);
        });
    }

    AF.queue = {
        init: init,
        onChange: onChange,
        add: add,
        get: get,
        all: function () { return items; },
        pending: pendingItems,
        patch: patch,
        remove: remove,
        removeSelected: removeSelected,
        clearFinished: clearFinished,
        clear: clear,
        render: render,
        setLocked: setLocked,
        isFinished: isFinished,
        applyTargetToAll: applyTargetToAll,
        resetForConversion: resetForConversion,
        selectAll: selectAll,
        moveSelection: moveSelection,
        selected: selectedItems,
        statusLabels: STATUS_LABELS
    };
})(window.AF);
