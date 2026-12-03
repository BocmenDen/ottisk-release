import { t } from '../i18n';
import { Bubble, Ottis } from '../ui/Ottis';
import { TopBar } from '../ui/TopBar';

export function NotFound() {
  return (
    <main class="screen">
      <TopBar title={t('stub.404Title')} flat />
      <div class="state">
        <Bubble delay={0.4}>{t('stub.404Text')}</Bubble>
        <Ottis mood="confused" width={96} />
      </div>
    </main>
  );
}
