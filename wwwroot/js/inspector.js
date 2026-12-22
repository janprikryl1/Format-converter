/* Levý panel: volba formátu, kvalita, zpracování zvuku, výstup a výkon. */

window.AF = window.AF || {};

(function (AF) {
    'use strict';

    var state = {
        category: 'video',
        format: 'mp4',
        outputFolder: null
    };

    var listeners = [];
    var dom = {};

    function init() {
        dom.tabs = document.getElementById('category-tabs');
        dom.formats = document.getElementById('formats');
        dom.applyToQueue = document.getElementById('apply-to-queue');
        dom.sameFolder = document.getElementById('same-folder');
        dom.outputFolder = document.getElementById('output-folder');
        dom.naming = document.getElementById('naming-scheme');
        dom.namingCustom = document.getElementById('naming-custom');
        dom.namingHint = document.getElementById('naming-hint');
        dom.normalize = document.getElementById('normalize-loudness');

        dom.tabs.addEventListener('click', function (event) {
            var tab = event.target.closest('[data-category]');
            if (tab) selectCategory(tab.dataset.category);
        });

        dom.formats.addEventListener('click', function (event) {
            var option = event.target.closest('[data-format]');
            if (option) selectFormat(option.dataset.format);
        });

        // Každá změna v panelu může ovlivnit, které volby mají smysl zobrazit.
        document.querySelector('.inspector').addEventListener('change', updateVisibility);
        dom.naming.addEventListener('change', function () {
            if (dom.naming.value === 'custom') dom.namingCustom.focus();
            updateVisibility();
        });

        dom.namingHint.textContent = 'Značky: [artist] [albumartist] [album] [title] [track] [year] [genre]';

        renderFormats();
        updateVisibility();
    }

    function onChange(callback) {
        listeners.push(callback);
    }

    function notify() {
        listeners.forEach(function (callback) {
            callback(state.format, state.category);
        });
    }

    function selectCategory(category) {
        if (state.category === category) return;
        state.category = category;

        Array.prototype.forEach.call(dom.tabs.children, function (tab) {
            tab.setAttribute('aria-selected', tab.dataset.category === category ? 'true' : 'false');
        });

        renderFormats();
        selectFormat(AF.catalog.formats[category][0].id);
    }

    function renderFormats() {
        var formats = AF.catalog.formats[state.category];
        dom.formats.textContent = '';

        formats.forEach(function (format) {
            var option = document.createElement('button');
            option.type = 'button';
            option.className = 'formats__item';
            option.dataset.format = format.id;
            option.setAttribute('role', 'option');
            option.setAttribute('aria-selected', format.id === state.format ? 'true' : 'false');

            var label = document.createElement('strong');
            label.textContent = format.label;

            var note = document.createElement('span');
            note.textContent = format.note;

            option.append(label, note);
            dom.formats.appendChild(option);
        });
    }

    function selectFormat(format) {
        state.format = format;
        state.category = AF.catalog.categoryOf(format);

        Array.prototype.forEach.call(dom.formats.children, function (option) {
            option.setAttribute('aria-selected', option.dataset.format === format ? 'true' : 'false');
        });

        updateVisibility();

        if (dom.applyToQueue.checked) {
            AF.queue.applyTargetToAll(format);
        }

        notify();
    }

    /** Zobrazí jen volby, které pro zvolený formát mají smysl. */
    function updateVisibility() {
        var format = state.format;
        var isAudio = AF.catalog.categoryOf(format) === 'audio';
        var isImage = AF.catalog.categoryOf(format) === 'image';
        var lossless = AF.catalog.isLossless(format);
        var mode = value('audio-mode');

        toggleSections('video', !isAudio && !isImage);
        toggleSections('audio', !isImage);
        toggleSections('image', isImage);
        toggleSections('audio-lossy', isAudio && !lossless);
        toggleSections('audio-vbr', isAudio && !lossless && mode === 'vbr');
        toggleSections('audio-cbr', isAudio && !lossless && mode === 'cbr');
        toggleSections('audio-flac', format === 'flac');
        toggleSections('bitdepth', format === 'flac' || format === 'wav');
        toggleSections('loudness', dom.normalize.checked);
        toggleSections('naming-custom', dom.naming.value === 'custom');
        toggleSections('output-folder', !dom.sameFolder.checked);
    }

    function toggleSections(name, visible) {
        document.querySelectorAll('[data-section="' + name + '"]').forEach(function (element) {
            element.hidden = !visible;
        });
    }

    function value(id) {
        var element = document.getElementById(id);
        return element ? element.value : '';
    }

    function numberValue(id) {
        return parseInt(value(id), 10) || 0;
    }

    function checked(id) {
        var element = document.getElementById(id);
        return !!(element && element.checked);
    }

    function namingScheme() {
        if (dom.naming.value === 'custom') {
            return dom.namingCustom.value.trim();
        }
        return dom.naming.value;
    }

    function settings() {
        return {
            qualityPreset: value('quality-preset'),
            resolution: value('resolution'),
            audioBitrate: value('video-audio-bitrate'),
            imageQuality: numberValue('image-quality'),
            outputFolder: dom.sameFolder.checked ? null : state.outputFolder,
            namingScheme: namingScheme(),
            overwriteExisting: checked('overwrite'),
            parallelism: numberValue('parallelism'),
            codec: {
                audioMode: value('audio-mode'),
                vbrQuality: numberValue('vbr-quality'),
                bitrate: value('audio-bitrate'),
                flacCompression: numberValue('flac-compression')
            },
            dsp: {
                normalizeLoudness: checked('normalize-loudness'),
                targetLoudness: parseFloat(value('target-loudness')) || -16,
                sampleRate: numberValue('sample-rate'),
                bitDepth: numberValue('bit-depth'),
                channels: numberValue('channels'),
                keepMetadata: checked('keep-metadata'),
                keepCoverArt: checked('keep-cover')
            }
        };
    }

    function setOutputFolder(folder) {
        state.outputFolder = folder;
        dom.outputFolder.textContent = folder || 'Nevybráno';
        dom.outputFolder.title = folder || '';
    }

    function needsOutputFolder() {
        return !dom.sameFolder.checked && !state.outputFolder;
    }

    AF.inspector = {
        init: init,
        onChange: onChange,
        settings: settings,
        setOutputFolder: setOutputFolder,
        needsOutputFolder: needsOutputFolder,
        format: function () { return state.format; }
    };
})(window.AF);
