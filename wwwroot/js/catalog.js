/* Seznam podporovaných formátů a pomocné funkce pro zobrazení. */

window.AF = window.AF || {};

(function (AF) {
    'use strict';

    var FORMATS = {
        video: [
            { id: 'mp4', label: 'MP4', note: 'H.264 · univerzální' },
            { id: 'mkv', label: 'MKV', note: 'více zvukových stop' },
            { id: 'webm', label: 'WebM', note: 'VP9 · pro web' },
            { id: 'mov', label: 'MOV', note: 'QuickTime' },
            { id: 'avi', label: 'AVI', note: 'starší přehrávače' },
            { id: 'gif', label: 'GIF', note: 'animace' }
        ],
        audio: [
            { id: 'mp3', label: 'MP3', note: 'LAME · všude' },
            { id: 'flac', label: 'FLAC', note: 'bezeztrátový' },
            { id: 'wav', label: 'WAV', note: 'PCM' },
            { id: 'm4a', label: 'M4A', note: 'AAC · Apple' },
            { id: 'aac', label: 'AAC', note: 'ztrátový' },
            { id: 'opus', label: 'Opus', note: 'nejlepší při nízkém toku' },
            { id: 'ogg', label: 'OGG', note: 'Vorbis' }
        ],
        image: [
            { id: 'png', label: 'PNG', note: 'bezeztrátový' },
            { id: 'jpg', label: 'JPG', note: 'fotografie' },
            { id: 'webp', label: 'WebP', note: 'úsporný' },
            { id: 'bmp', label: 'BMP', note: 'bitmapa' },
            { id: 'ico', label: 'ICO', note: 'ikona 256×256' }
        ]
    };

    var LOSSLESS = ['flac', 'wav'];

    var ICONS = {
        video: '<path d="M2.5 4h11v8h-11z"/><path d="M6.5 6.5l3.5 1.5-3.5 1.5z"/>',
        audio: '<path d="M6 10.5V3.5l7-1.2v7"/><circle cx="4.3" cy="11.2" r="1.8"/><circle cx="11.3" cy="10.2" r="1.8"/>',
        image: '<path d="M2.5 3.5h11v9h-11z"/><circle cx="6" cy="6.5" r="1"/><path d="M3 11.5l3.5-3 3 2.5 2-1.5 2 2"/>',
        other: '<path d="M4 2.5h5l3 3v8H4z"/><path d="M9 2.5v3h3"/>'
    };

    /** Formáty, do kterých lze daný druh souboru převést. */
    function targetsFor(kind) {
        if (kind === 'audio') return FORMATS.audio;
        if (kind === 'image') return FORMATS.image;
        if (kind === 'video') return FORMATS.video.concat(FORMATS.audio);
        return FORMATS.video.concat(FORMATS.audio, FORMATS.image);
    }

    function categoryOf(format) {
        var keys = ['video', 'audio', 'image'];
        for (var i = 0; i < keys.length; i++) {
            var match = FORMATS[keys[i]].some(function (item) {
                return item.id === format;
            });
            if (match) return keys[i];
        }
        return 'video';
    }

    function isLossless(format) {
        return LOSSLESS.indexOf(format) !== -1;
    }

    function icon(kind, className) {
        return '<svg class="' + (className || 'icon') + '" viewBox="0 0 16 16">' +
            (ICONS[kind] || ICONS.other) + '</svg>';
    }

    function plural(count, one, few, many) {
        if (count === 1) return one;
        if (count >= 2 && count <= 4) return few;
        return many;
    }

    AF.catalog = {
        formats: FORMATS,
        targetsFor: targetsFor,
        categoryOf: categoryOf,
        isLossless: isLossless,
        icon: icon,
        plural: plural
    };
})(window.AF);
