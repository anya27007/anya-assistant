// SPDX-License-Identifier: GPL-3.0-or-later

(() => {
    'use strict';
    const A = window.Anya;
    const { $, api, asset } = A;
    const pages = [...document.querySelectorAll('nav button[data-page]')];
    const session = { state:null, request:null, capture:null, autoOpen:new Set(), unlimitedIterations:new Set() };
    let revision = 0;

    function menu(open) {
        document.body.classList.toggle('open', open);
        $('#menu').setAttribute('aria-expanded', String(open));
    }

    function navigate(page) {
        menu(false);
        if (document.body.dataset.view !== page) A.voice.leave();
        document.body.dataset.view = page;
        for (const button of pages) {
            const name = button.dataset.page;
            const active = name === page;
            $('#'+name).hidden = !active;
            if (active) button.setAttribute('aria-current','page');
            else button.removeAttribute('aria-current');
            button.querySelector('img').src = asset(name + (active ? '-active' : ''));
        }
        if (page === 'chat') $('#log').scrollTop = $('#log').scrollHeight;
        if (page === 'history') A.history.search();
        if (page === 'voice') $('#transcript').scrollTop = $('#transcript').scrollHeight;
        if (page === 'settings') A.settings.activate();
    }

    async function refresh(reload = false) {
        if (A.offline) return;
        const current = ++revision;
        const state = await api('state');
        if (revision !== current) return;
        const old = session.state;
        session.state = state;
        if (old && old.tools.join() !== state.tools.join()) A.commands.invalidate();
        A.chat.render(state, reload || old?.user.chat !== state.user.chat);
        A.voice.render(state);
        A.history.render(state);
        A.settings.render(state);
        A.tools.render(state);
    }

    pages.forEach(button => button.onclick = () => navigate(button.dataset.page));
    $('#menu').onclick = () => menu(!document.body.classList.contains('open'));
    document.addEventListener('click', e => {
        if (!e.target.closest('aside,#menu')) menu(false);
    });
    Object.assign(A, { session, navigate, refresh });
})();
