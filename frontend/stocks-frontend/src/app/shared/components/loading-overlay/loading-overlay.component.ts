import { Component, ChangeDetectionStrategy } from '@angular/core';

@Component({
  selector: 'app-loading-overlay',
  standalone: true,
  templateUrl: './loading-overlay.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrls: ['./loading-overlay.component.css']
})
export class LoadingOverlayComponent {}
