import { Directive, inject, Input, TemplateRef, ViewContainerRef, OnDestroy } from '@angular/core';
import { ConfigStateService } from '@abp/ng.core';
import { Subscription } from 'rxjs';

/**
 * 按权限点渲染元素：无权时整个元素不渲染（隐藏而非置灰）。
 *
 * 用法：
 * - 单权限：`<button *appMesPermission="'Mes.Materials.Create'">新增物料</button>`
 * - 任一命中：`<button *appMesPermission="['Mes.Materials.Create','Mes.Materials.Update']">保存</button>`
 *
 * 口径说明（回归清单 5.4）：权限点未加载完成时默认渲染，避免首屏按钮闪烁消失；
 * 配置加载完成后按 `auth.grantedPolicies` 的真实值决定是否渲染。
 * 权限点名称与后端 `MesPermissions` 一致。
 */
@Directive({
  selector: '[appMesPermission]',
  standalone: true,
})
export class MesPermissionDirective implements OnDestroy {
  private readonly templateRef = inject(TemplateRef<unknown>);
  private readonly viewContainer = inject(ViewContainerRef);
  private readonly configState = inject(ConfigStateService);

  private policies: string[] = [];
  private granted = true;
  private subscription?: Subscription;

  @Input()
  set appMesPermission(policy: string | string[] | null | undefined) {
    const list = (Array.isArray(policy) ? policy : [policy])
      .filter((item): item is string => !!item && item.trim().length > 0)
      .map(item => item.trim());

    this.policies = list;
    this.subscription?.unsubscribe();
    this.subscription = undefined;

    if (list.length === 0) {
      this.granted = true;
      this.render();
      return;
    }

    this.subscription = this.configState.getOne$('auth').subscribe(auth => {
      const grantedPolicies = (auth?.grantedPolicies ?? null) as Record<string, boolean> | null;
      // 权限点未加载完成时默认渲染，加载完成后按真实值决定
      this.granted = grantedPolicies ? list.some(item => grantedPolicies[item] === true) : true;
      this.render();
    });
  }

  ngOnDestroy(): void {
    this.subscription?.unsubscribe();
  }

  private render(): void {
    this.viewContainer.clear();
    if (this.granted) {
      this.viewContainer.createEmbeddedView(this.templateRef);
    }
  }
}
