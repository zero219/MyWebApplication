
using Common.Helpers;
using Dal.Interfaces;
using Dal.Data;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Threading.Tasks;

namespace Dal
{
    public class BaseRepository<TEntity> : IBaseRepository<TEntity>,IDisposable where TEntity : class, new()
    {
        private readonly RoutineDbContext _context;

        public BaseRepository(RoutineDbContext context)
        {
            //如果 ?? 运算符的左操作数非空，该运算符将返回左操作数，否则返回右操作数。
            _context = context ?? throw new ArgumentException(nameof(context));
        }

        /// <summary>
        /// 添加
        /// </summary>
        /// <param name="entity"></param>
        /// <returns></returns>
        public TEntity Create(TEntity entity)
        {
            _context.Set<TEntity>().Add(entity);
            return entity;
        }

        /// <summary>
        /// 添加(异步)
        /// </summary>
        /// <param name="entity"></param>
        /// <returns></returns>
        public async Task<TEntity> CreateAsync(TEntity entity)
        {
            await _context.Set<TEntity>().AddAsync(entity);
            return entity;
        }

        /// <summary>
        /// 修改
        /// </summary>
        /// <param name="entity"></param>
        public void Update(TEntity entity)
        {
            //修改全部属性
            _context.Entry(entity).State = EntityState.Modified;
        }

        /// <summary>
        /// 删除
        /// </summary>
        /// <param name="entity"></param>
        public void Delete(TEntity entity)
        {
            _context.Entry<TEntity>(entity).State = EntityState.Deleted;
        }

        /// <summary>
        /// 获取全部数据
        /// </summary>
        /// <param name="str"></param>
        /// <returns></returns>
        public IQueryable<TEntity> GetAll(string str)
        {
            return string.IsNullOrEmpty(str) ? _context.Set<TEntity>().AsQueryable() : _context.Set<TEntity>().Include(str).AsQueryable();
        }

        /// <summary>
        /// 条件查询
        /// </summary>
        /// <param name="where"></param>
        /// <returns></returns>
        public IQueryable<TEntity> GetByWhere(Expression<Func<TEntity, bool>> where)
        {
            return _context.Set<TEntity>().Where<TEntity>(where).AsQueryable();
        }

        /// <summary>
        /// 条件查询(异步),转对象
        /// </summary>
        /// <param name="where"></param>
        /// <returns></returns>
        public async Task<TEntity> GetByWhereFirstOrDefaultAsync(Expression<Func<TEntity, bool>> where)
        {
            return await _context.Set<TEntity>().Where(where).FirstOrDefaultAsync();
        }

        /// <summary>
        /// 分页
        /// </summary>
        /// <param name="pageNumber"></param>
        /// <param name="pageSize"></param>
        /// <param name="whereLambda"></param>
        /// <param name="orderBy"></param>
        /// <param name="keyValuePairs"></param>
        /// <returns></returns>
        public PageList<TEntity> GetPageOrderByQuery(int pageNumber, int pageSize,
            Expression<Func<TEntity, bool>> whereLambda, string orderBy,
            Dictionary<string, PropertyMappingValue> keyValuePairs)
        {
            IQueryable<TEntity> queryable;

            if (whereLambda != null)
            {
                queryable = _context.Set<TEntity>().Where<TEntity>(whereLambda.Compile()).AsQueryable();
            }
            else
            {
                queryable = _context.Set<TEntity>().AsQueryable();
            }
            //Compile()将表达式树描述的 lambda 表达式编译为可执行代码，并生成表示 lambda 表达式的委托
            //var queryable = _context.Set<TEntity>().Where<TEntity>(whereLambda.Compile()).AsQueryable();
            var count = queryable.Count();

            //排序
            if (!string.IsNullOrWhiteSpace(orderBy))
            {
                queryable = queryable.ApplySort(orderBy, keyValuePairs);
            }
            List<TEntity> rows;
            rows = queryable.Skip<TEntity>((pageNumber - 1) * pageSize).Take<TEntity>(pageSize).ToList();

            return new PageList<TEntity>(rows, count, pageNumber, pageSize);
        }

        /// <summary>
        /// 事务
        /// </summary>
        /// <typeparam name="T"></typeparam>
        /// <param name="t"></param>
        /// <param name="func">
        /// 业务操作委托。**只负责改状态**(Add / Update / 改属性),不要在委托里调用 Save()。
        /// 落库统一由本方法在提交前执行一次 SaveChanges 完成;
        /// 委托里再调 Save 属于重复提交,而且会让事务边界变得难以推理。
        /// </param>
        /// <returns></returns>
        public T TransactionDo<T>(T t, Func<T, T> func)
        {
            // 事务对象交给 using 托管:异常时 Dispose 会自动回滚未提交的事务并释放连接,
            // 不需要手动 Rollback —— 手动 Rollback 在事务尚未开启或已被隐式回滚时会抛
            // InvalidOperationException,把真正的原始异常盖掉。
            using var transaction = _context.Database.BeginTransaction();
            try
            {
                var result = func(t);
                _context.SaveChanges();
                transaction.Commit();
                return result;
            }
            catch
            {
                // Rollback 只回滚数据库,EF 内存里的实体仍然是 Modified / Added。
                // 不清掉的话,同一个 scope 后续任意一次 SaveChanges 都会把已经回滚的变更
                // 重新提交(后台服务用一个 scope 贯穿整个消费循环,这种污染会真实发生)。
                _context.ChangeTracker.Clear();
                // 用 throw; 保留原始堆栈,throw ex 会把栈重置到这一行
                throw;
            }
        }

        /// <summary>
        /// 异步事务
        /// </summary>
        /// <typeparam name="T"></typeparam>
        /// <param name="t"></param>
        /// <param name="func">
        /// 业务操作委托。**只负责改状态**(Add / Update / 改属性),不要在委托里调用 SaveAsync()。
        /// 落库统一由本方法在提交前执行一次 SaveChangesAsync 完成。
        /// </param>
        /// <returns></returns>
        public async Task<T> TransactionDoAsync<T>(T t, Func<T, Task<T>> func)
        {
            // 同同步版本:await using 托管事务生命周期,异常时自动回滚 + 释放
            await using var transaction = await _context.Database.BeginTransactionAsync();
            try
            {
                var result = await func(t);
                await _context.SaveChangesAsync();
                await transaction.CommitAsync();
                return result;
            }
            catch
            {
                // 清掉已回滚的脏状态,避免同 scope 后续 SaveChanges 把它们重新提交
                _context.ChangeTracker.Clear();
                // 用 throw; 保留原始堆栈
                throw;
            }
        }
        /// <summary>
        /// 保存
        /// </summary>
        /// <returns></returns>
        public bool Save()
        {
            return _context.SaveChanges() >= 0;
        }

        /// <summary>
        /// 保存(异步)
        /// </summary>
        /// <returns></returns>
        public async Task<bool> SaveAsync()
        {
            return await _context.SaveChangesAsync() >= 0;
        }

        /// <summary>
        /// 释放
        /// </summary>
        public void Dispose()
        {
            _context.Dispose();
        }

        /// <summary>
        /// 释放资源(异步)
        /// </summary>
        /// <returns></returns>
        public Task DisposeAsync()
        {
            return Task.Run(() =>
            {
                _context.Dispose();
            });
        }
    }
}
